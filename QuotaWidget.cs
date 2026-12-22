using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuotaWidget {
    sealed class Reading {
        public string Compact, Details;
        public double? FiveHourRemaining, WeekRemaining;
        public DateTime? FiveReset, WeekReset;
        public Dictionary<string,decimal> Balances = new Dictionary<string,decimal>();
        public DateTime At = DateTime.Now;
    }
    static class Data {
        public static Dictionary<string,object> Obj(object v) {
            var d = v as Dictionary<string,object>;
            if (d == null) throw new FormatException("数据格式不受支持");
            return d;
        }
        public static object Get(Dictionary<string,object> d, string k) { object v; return d.TryGetValue(k,out v) ? v : null; }
        public static Dictionary<string,object> Json(string s) { return Obj(new JavaScriptSerializer().DeserializeObject(s)); }
        static double Number(object v) {
            if (!(v is int || v is long || v is decimal || v is double || v is float)) throw new FormatException("缺少有效数值");
            double n = Convert.ToDouble(v,CultureInfo.InvariantCulture);
            if (Double.IsNaN(n) || Double.IsInfinity(n)) throw new FormatException("数值无效");
            return n;
        }
        static string Window(object v, Reading reading) {
            var w = Obj(v);
            double used = Number(Get(w,"usedPercent"));
            if (used < 0 || used > 100) throw new FormatException("使用率超出范围");
            object mins = Get(w,"windowDurationMins");
            string label = "周期";
            if (mins != null) {
                double m = Number(mins);
                if (m == 300) reading.FiveHourRemaining = 100-used;
                if (m == 10080) reading.WeekRemaining = 100-used;
                if (m <= 0) throw new FormatException("周期无效");
                label = m % 1440 == 0 ? (m/1440).ToString("0.##")+"天" : m % 60 == 0 ? (m/60).ToString("0.##")+"小时" : m.ToString("0.##")+"分钟";
            }
            string reset = "重置时间未知";
            if (Get(w,"resetsAt") != null) {
                double seconds = Number(Get(w,"resetsAt"));
                DateTime local = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds).ToLocalTime();
                if(mins!=null && Number(mins)==300)reading.FiveReset=local;
                if(mins!=null && Number(mins)==10080)reading.WeekReset=local;
                reset = "重置 " + local.ToString("MM-dd HH:mm");
            }
            return label+"剩余 "+(100-used).ToString("0.#",CultureInfo.InvariantCulture)+"%（"+reset+"）";
        }
        public static Reading Codex(Dictionary<string,object> result) {
            object bucket = null;
            var buckets = Get(result,"rateLimitsByLimitId") as Dictionary<string,object>;
            if (buckets != null) bucket = Get(buckets,"codex");
            if (bucket == null) bucket = Get(result,"rateLimits");
            var b = Obj(bucket);
            var reading = new Reading();
            var lines = new List<string>();
            if (Get(b,"primary") != null) lines.Add(Window(Get(b,"primary"),reading));
            if (Get(b,"secondary") != null) lines.Add(Window(Get(b,"secondary"),reading));
            if (lines.Count == 0) throw new FormatException("账户没有返回订阅限额窗口");
            var shortLines = new List<string>();
            foreach (string line in lines) shortLines.Add(line.Split('（')[0].Replace("小时剩余 ","h ").Replace("天剩余 ","d ").Replace("分钟剩余 ","m ").Replace("周期剩余 ","周期 "));
            reading.Compact = "Codex  "+String.Join(" · ",shortLines);
            reading.Details = String.Join(Environment.NewLine,lines);
            return reading;
        }
        static decimal Money(object v) {
            decimal n;
            if (!(v is string) || !Decimal.TryParse((string)v, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)) throw new FormatException("余额格式无效");
            return n;
        }
        public static Reading DeepSeek(Dictionary<string,object> d) {
            if (!(Get(d,"is_available") is bool)) throw new FormatException("缺少账户可用状态");
            bool available = (bool)d["is_available"];
            var items = Get(d,"balance_infos") as object[];
            if (items == null || items.Length == 0) throw new FormatException("未返回余额");
            var lines = new List<string>(); var compact = new List<string>();
            var balances=new Dictionary<string,decimal>();
            foreach (object item in items) {
                var b = Obj(item);
                string currency = Get(b,"currency") as string;
                if (String.IsNullOrWhiteSpace(currency) || currency.Length > 8) throw new FormatException("币种无效");
                decimal total = Money(Get(b,"total_balance"));
                decimal grant = Money(Get(b,"granted_balance"));
                decimal topup = Money(Get(b,"topped_up_balance"));
                balances[currency]=total;
                compact.Add((currency=="CNY" ? "¥" : currency=="USD" ? "$" : currency+" ")+total.ToString("0.##",CultureInfo.InvariantCulture));
                lines.Add(currency+" 总余额 "+total.ToString(CultureInfo.InvariantCulture)+"；赠金 "+grant.ToString(CultureInfo.InvariantCulture)+"；充值 "+topup.ToString(CultureInfo.InvariantCulture));
            }
            return new Reading { Balances=balances, Compact = "DeepSeek  "+String.Join(" / ",compact)+(available ? "" : "（不可调用）"), Details = (available ? "账户可调用" : "账户不可调用")+Environment.NewLine+String.Join(Environment.NewLine,lines) };
        }
    }
    static class LocalState {
        internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuotaWidget");
        const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName="QuotaWidget";
        static readonly byte[] Entropy=Encoding.UTF8.GetBytes("QuotaWidget.DeepSeek.v1");
        internal static byte[] Protect(string value) { return ProtectedData.Protect(Encoding.UTF8.GetBytes(value),Entropy,DataProtectionScope.CurrentUser); }
        internal static string Unprotect(byte[] value) { return Encoding.UTF8.GetString(ProtectedData.Unprotect(value,Entropy,DataProtectionScope.CurrentUser)); }
        internal static void AtomicWrite(string path,byte[] data) {
            string directory=Path.GetDirectoryName(path);Directory.CreateDirectory(directory);
            string temp=Path.Combine(directory,".write-"+Guid.NewGuid().ToString("N"));
            try { File.WriteAllBytes(temp,data);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path); }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }
        internal static bool ValidKey(string value) { if(String.IsNullOrWhiteSpace(value))return false;foreach(char c in value)if(Char.IsWhiteSpace(c)||Char.IsControl(c))return false;return true; }
        internal static string LoadKey() { string path=Path.Combine(Root,"deepseek.key");if(!File.Exists(path))return null;string key=Unprotect(File.ReadAllBytes(path));if(!ValidKey(key))throw new FormatException();return key; }
        internal static void SaveKey(string value) { AtomicWrite(Path.Combine(Root,"deepseek.key"),Protect(value)); }
        internal static void ClearKey() { string path=Path.Combine(Root,"deepseek.key");if(File.Exists(path))File.Delete(path); }
        internal static Point Clamp(Point location,Size size,Rectangle bounds) { return new Point(Math.Max(bounds.Left,Math.Min(location.X,bounds.Right-size.Width)),Math.Max(bounds.Top,Math.Min(location.Y,bounds.Bottom-size.Height))); }
        internal static Point? LoadPosition() {
            string path=Path.Combine(Root,"position.json");if(!File.Exists(path))return null;
            var d=Data.Json(File.ReadAllText(path));return new Point(Convert.ToInt32(d["x"],CultureInfo.InvariantCulture),Convert.ToInt32(d["y"],CultureInfo.InvariantCulture));
        }
        internal static void SavePosition(Point position) { AtomicWrite(Path.Combine(Root,"position.json"),Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new {x=position.X,y=position.Y}))); }
        internal static void ResetPosition() { string path=Path.Combine(Root,"position.json");if(File.Exists(path))File.Delete(path); }
        internal static string StartupCommand(string exe) { return "\""+exe+"\""; }
        static string StartupValue() { using(var k=Registry.CurrentUser.OpenSubKey(RunPath)) { object v=k==null ? null : k.GetValue(RunName);return v==null ? null : v as string ?? "<conflicting-value>"; } }
        static bool Owned(string command) {
            if(command==null || command.Length<3 || command[0]!='"' || command[command.Length-1]!='"')return false;
            try { string path=command.Substring(1,command.Length-2);string file=Path.GetFileName(path);return String.Equals(Path.GetDirectoryName(path),AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase) && (String.Equals(file,"QuotaWidget.exe",StringComparison.OrdinalIgnoreCase) || (file.StartsWith("QuotaWidget-next-",StringComparison.OrdinalIgnoreCase) && file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))); }catch { return false; }
        }
        internal static bool StartupEnabled() { return Owned(StartupValue()); }
        internal static void SetStartup(bool enabled) {
            string current=StartupValue();if(current!=null && !Owned(current))throw new InvalidOperationException("同名自启动项不属于当前小组件，未覆盖；请检查 QuotaWidget 自启动项");
            using(var k=Registry.CurrentUser.CreateSubKey(RunPath)) {
                if(enabled) { string command=StartupCommand(Application.ExecutablePath);if(!String.Equals(current,command,StringComparison.Ordinal))k.SetValue(RunName,command,RegistryValueKind.String); }
                else if(current!=null)k.DeleteValue(RunName,false);
            }
        }
        internal static void RefreshStartupIfEnabled() { if(StartupEnabled())SetStartup(true); }
    }
    static class Providers {
        public static string SelectedCodex;
        internal static string InstalledCodex(string[] roots) {
            var files=new List<string>();
            foreach(string root in roots) {
                if(String.IsNullOrWhiteSpace(root))continue;
                try {
                    string direct=Path.Combine(root,"codex.exe"); if(File.Exists(direct))files.Add(direct);
                    if(Directory.Exists(root))foreach(string dir in Directory.GetDirectories(root)) {
                        string candidate=Path.Combine(dir,"codex.exe"); if(File.Exists(candidate))files.Add(candidate);
                    }
                } catch(IOException) { } catch(UnauthorizedAccessException) { } catch(ArgumentException) { }
            }
            files.Sort(delegate(string a,string b) { int cmp=File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); return cmp!=0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a,b); });
            return files.Count>0 ? files[0] : null;
        }
        public static string FindCodex() {
            if(!String.IsNullOrWhiteSpace(SelectedCodex)) {
                if(File.Exists(SelectedCodex))return SelectedCodex;
                throw new InvalidOperationException("手选 Codex 路径已失效，请重新选择或恢复自动发现");
            }
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) {
                if(String.IsNullOrWhiteSpace(dir))continue;
                try { string p = Path.Combine(dir.Trim('"'),"codex.exe"); if (File.Exists(p)) return p; } catch (ArgumentException) { }
            }
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string profile=Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string found=InstalledCodex(new [] { Path.Combine(local,"OpenAI","Codex","bin"),Path.Combine(profile,"AppData","Local","OpenAI","Codex","bin") });
            if(found!=null)return found;
            throw new InvalidOperationException("找不到 codex.exe，请右键手选 Codex 程序路径，或先安装并登录 Codex CLI");
        }
        static async Task<Dictionary<string,object>> Reply(Process p, int id, CancellationToken token) {
            var deadline = Task.Delay(20000,token);
            while (true) {
                var read = p.StandardOutput.ReadLineAsync();
                if (await Task.WhenAny(read,deadline) != read) { token.ThrowIfCancellationRequested(); throw new TimeoutException("Codex 查询超时"); }
                string line = await read;
                if (line == null) throw new InvalidOperationException("Codex 服务已退出，请检查 CLI 登录状态");
                Dictionary<string,object> d;
                try { d = Data.Json(line); } catch (Exception) { continue; }
                if (Data.Get(d,"id") == null || Convert.ToString(d["id"],CultureInfo.InvariantCulture) != id.ToString()) continue;
                if (Data.Get(d,"error") != null) throw new InvalidOperationException("Codex 拒绝额度查询，请确认 CLI 已通过 ChatGPT 登录且支持此接口");
                return Data.Obj(Data.Get(d,"result"));
            }
        }
        public static async Task<Reading> Codex(CancellationToken token) {
            using (var p = new Process()) {
                p.StartInfo = new ProcessStartInfo(FindCodex(),"app-server") { UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
                p.ErrorDataReceived += delegate { }; // Drain stderr without recording account data.
                try {
                    p.Start(); p.BeginErrorReadLine();
                    using (token.Register(delegate { try { if (!p.HasExited) p.Kill(); } catch { } })) {
                        p.StandardInput.AutoFlush = true;
                        await p.StandardInput.WriteLineAsync("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"quota_widget\",\"title\":\"Quota Widget\",\"version\":\"0.1.0\"}}}");
                        await Reply(p,1,token);
                        await p.StandardInput.WriteLineAsync("{\"method\":\"initialized\",\"params\":{}}");
                        await p.StandardInput.WriteLineAsync("{\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}");
                        return Data.Codex(await Reply(p,2,token));
                    }
                } finally { try { if (!p.HasExited) { p.Kill(); p.WaitForExit(2000); } } catch { } }
            }
        }
        public static async Task<Reading> DeepSeek(string key, CancellationToken token) {
            using (var client = new HttpClient()) {
                client.Timeout = TimeSpan.FromSeconds(20);
                using (var request = new HttpRequestMessage(HttpMethod.Get,"https://api.deepseek.com/user/balance")) {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",key);
                    using (var response = await client.SendAsync(request,token)) {
                        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException("DeepSeek 密钥无效（401）");
                        if ((int)response.StatusCode == 429) throw new InvalidOperationException("DeepSeek 请求过频（429），请稍后刷新");
                        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("DeepSeek 查询失败，HTTP "+(int)response.StatusCode);
                        return Data.DeepSeek(Data.Json(await response.Content.ReadAsStringAsync()));
                    }
                }
            }
        }
    }
    sealed class Widget : Form {
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer appearance = new System.Windows.Forms.Timer();
        readonly CancellationTokenSource closing = new CancellationTokenSource();
        Reading codex, deepseek;
        string cxError="等待刷新", dsError="尚未设置密钥", key;
        string storageWarning;
        bool busy, dead, dragging, refreshPending; Point anchor, origin;
        readonly bool demo;
        readonly DailyUsage daily;
        bool ring=true;
        string usageWarning;
        UsagePopup popup;
        static readonly string ThemePath=Path.Combine(LocalState.Root,"theme.txt");
        int currentDpi=96; bool lightTheme;
        [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls,string name);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X,Y; public NativePoint(int x,int y) { X=x;Y=y; } }
        [StructLayout(LayoutKind.Sequential)] struct NativeSize { public int Width,Height; public NativeSize(int w,int h) { Width=w;Height=h; } }
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend { public byte Op,Flags,Alpha,Format; }
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref NativePoint pos,ref NativeSize size,IntPtr src,ref NativePoint zero,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle |= 0x80000 | 0x80 | 0x08000000; return p; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        static bool IsLight() {
            try { using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) { return k==null || Convert.ToInt32(k.GetValue("SystemUsesLightTheme",1))!=0; } } catch { return true; }
        }
        void KeepOnTop() { if(!dead && Visible && IsHandleCreated)SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010); }
        int ReadDpi() { try { uint dpi=GetDpiForWindow(Handle); return dpi>0 ? (int)dpi : 96; } catch(EntryPointNotFoundException) { using(var g=CreateGraphics())return (int)g.DpiX; } }
        static Font DisplayFont(float scale) {
            return new Font("Segoe UI Semibold",11.5f*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        }
        internal static void DrawMeter(Graphics g, Font font, string line, int pad, int row, float scale, double remaining, Color ink) {
            int start=line.IndexOf(" 5h ",StringComparison.Ordinal);
            if(start<0)return;
            int end=line.IndexOf('%',++start);
            if(end<0)return;
            using(var fmt=new StringFormat(StringFormat.GenericTypographic)) {
                fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                float x=pad+g.MeasureString(line.Substring(0,start),font,Int32.MaxValue,fmt).Width;
                float width=g.MeasureString(line.Substring(start,end-start+1),font,Int32.MaxValue,fmt).Width;
                if(x+width>g.VisibleClipBounds.Right-pad)return;
                const int count=10;
                float gap=Math.Max(1,scale), pitch=(width+gap)/count;
                float h=Math.Max(1,(float)Math.Round(1.5f*scale));
                float y=pad+row-h;
                var previous=g.SmoothingMode;
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var off=new SolidBrush(Color.FromArgb(48,ink)))
                using(var on=new SolidBrush(Color.FromArgb(198,ink))) {
                    for(int i=0;i<count;i++) {
                        float fill=(float)Math.Max(0,Math.Min(1,remaining/10-i));
                        float left=x+i*pitch;
                        g.FillRectangle(off,left,y,pitch-gap,h);
                        if(fill>0)g.FillRectangle(on,left,y,(pitch-gap)*fill,h);
                    }
                }
                g.SmoothingMode=previous;
            }
        }
        internal static Size MeasureTextBlock(float dpi,string a,string b,out int lineHeight,out int pad,int minWidth=150) {
            float scale=dpi/96f; pad=(int)Math.Ceiling(4*scale);
            using(var bitmap=new Bitmap(1,1))using(var g=Graphics.FromImage(bitmap))using(var font=DisplayFont(scale)) {
                lineHeight=(int)Math.Ceiling(font.GetHeight(g))+(int)Math.Ceiling(2*scale);
                float width=Math.Max(g.MeasureString(a,font,Int32.MaxValue,StringFormat.GenericTypographic).Width,g.MeasureString(b,font,Int32.MaxValue,StringFormat.GenericTypographic).Width);
                return new Size((int)Math.Ceiling(Math.Min(320*scale,Math.Max(minWidth*scale,width+2*pad+4*scale))),2*lineHeight+2*pad);
            }
        }
        public Widget(bool isDemo, bool smoke) {
            demo = isDemo;
            daily=demo?DailyUsage.Demo():new DailyUsage();
            if(!demo) {
                try { key=LocalState.LoadKey(); }catch { storageWarning="本地加密密钥读取失败，请重新设置密钥。"; }
                try { LocalState.RefreshStartupIfEnabled(); }catch { storageWarning="自启动路径更新失败，请在菜单检查。"; }
            }
            Text="额度小条"; FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
            AutoScaleMode=AutoScaleMode.None; StartPosition=FormStartPosition.Manual; Cursor=Cursors.Hand;
            MouseDown+=Down; MouseMove+=MovePointer; MouseUp+=Up;
            var menu = new ContextMenuStrip();
            if(!demo)try { ring=!File.Exists(ThemePath)||File.ReadAllText(ThemePath)!="classic"; }
            catch { storageWarning="主题读取失败"; }
            var themes=new ToolStripMenuItem("主题");
            var circle=themes.DropDownItems.Add("透明圆环") as ToolStripMenuItem;
            var classic=themes.DropDownItems.Add("单色刻度") as ToolStripMenuItem;
            themes.DropDownOpening+=delegate { circle.Checked=ring; classic.Checked=!ring; };
            circle.Click+=delegate { SwitchTheme(true); };
            classic.Click+=delegate { SwitchTheme(false); };
            menu.Items.Add(themes);
            menu.Items.Add("刷新",null,async delegate { await RefreshData(); });
            menu.Items.Add("详情",null,delegate { Details(); });
            menu.Items.Add(new ToolStripSeparator());
            var keys=new ToolStripMenuItem("DeepSeek 密钥");
            menu.Items.Add(keys);
            keys.DropDownItems.Add("设置密钥…",null,delegate { SetKey(); });
            keys.DropDownItems.Add("清除密钥",null,delegate {
                if(demo)return;key=null;deepseek=null;dsError="尚未设置密钥";
                try { LocalState.ClearKey();storageWarning=null; }catch { storageWarning="本地密钥删除失败，内存密钥已清除；请检查本机文件权限。";MessageBox.Show(this,storageWarning); } Render();
            });
            var paths=new ToolStripMenuItem("Codex 路径");
            menu.Items.Add(paths);
            paths.DropDownItems.Add("选择程序…",null,delegate { SelectCodex(); });
            paths.DropDownItems.Add("恢复自动发现",null,delegate { Providers.SelectedCodex=null; ScheduleRefresh(); });

            var startup=new ToolStripMenuItem("开机自启动") { Enabled=!demo };
            menu.Items.Add(startup);
            menu.Opening+=delegate { if(!demo)try { startup.Checked=LocalState.StartupEnabled(); }catch { startup.Checked=false; } };
            startup.Click+=delegate { try { LocalState.SetStartup(!LocalState.StartupEnabled());startup.Checked=LocalState.StartupEnabled(); }catch(InvalidOperationException ex) { MessageBox.Show(this,ex.Message); }catch { MessageBox.Show(this,"自启动设置失败，请检查当前用户权限。"); } };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("回到天气旁",null,delegate {
                if(!demo)try { LocalState.ResetPosition(); }catch { storageWarning="保存的位置清除失败。"; }
                Show(); Place(); KeepOnTop();
            });
            menu.Items.Add("显示/隐藏",null,delegate { if (Visible) Hide(); else { Show(); Render(); KeepOnTop(); } });
            menu.Items.Add("退出",null,delegate { Close(); });
            ContextMenuStrip=menu;
            tray.Icon=SystemIcons.Information; tray.Text="额度小条：点击查看详情"; tray.ContextMenuStrip=menu; tray.Visible=true;
            tray.DoubleClick+=delegate { Show(); Render(); KeepOnTop(); Details(); };
            timer.Interval=120000; timer.Tick+=async delegate { await RefreshData(); };
            appearance.Interval=750; appearance.Tick+=delegate { bool theme=IsLight(); int dpi=ReadDpi(); if(theme!=lightTheme || dpi!=currentDpi) { lightTheme=theme;currentDpi=dpi;Render(); } KeepOnTop(); };
            Shown+=async delegate { currentDpi=ReadDpi();lightTheme=IsLight();Render();Place();
                ModernMenu.Style(menu,lightTheme,currentDpi);
                if(!demo)try { var saved=LocalState.LoadPosition();if(saved.HasValue)Location=LocalState.Clamp(saved.Value,Size,Screen.FromPoint(saved.Value).Bounds); }catch { storageWarning="保存的位置读取失败，已使用默认位置。"; }
                KeepOnTop();timer.Start();appearance.Start();await RefreshData();if(smoke && !dead)Details(); };
            VisibleChanged+=delegate { if(Visible && IsHandleCreated) { Render();KeepOnTop(); } };
            FormClosed+=delegate { dead=true; timer.Stop();appearance.Stop();closing.Cancel();tray.Visible=false;tray.Dispose();timer.Dispose();appearance.Dispose();key=null; };
            if (smoke) { var exit=new System.Windows.Forms.Timer { Interval=2000 }; exit.Tick+=delegate { exit.Stop(); exit.Dispose(); Close(); }; exit.Start(); }
        }
        internal static Point WeatherPoint(Rectangle screen,Rectangle taskbar,Size size,int dpi) {
            // 自动隐藏时，任务栏可能仅有几像素可见，甚至位于相邻屏幕。
            Rectangle visible=Rectangle.Intersect(screen,taskbar);
            bool valid=visible.Width>=screen.Width/2 && visible.Height>0 && visible.Height<screen.Height/3;
            int x=screen.Left+(int)Math.Round(82*dpi/96f);
            int margin=Math.Max(1,(int)Math.Round(4*dpi/96f));
            int y=screen.Bottom-size.Height-margin;
            if(valid) {
                if(visible.Height>=size.Height)y=visible.Top+(visible.Height-size.Height)/2;
                else if(visible.Top<=screen.Top+margin)y=screen.Top+margin;
            }
            return LocalState.Clamp(new Point(x,y),size,screen);
        }
        void Place() {
            Rectangle screen=Screen.PrimaryScreen.Bounds; Rect r;
            Rectangle taskbar=GetWindowRect(FindWindow("Shell_TrayWnd",null),out r)
                ? Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom) : Rectangle.Empty;
            // 先移到主屏，等窗口接收目标屏缩放后按实际尺寸重新定位。
            Location=WeatherPoint(screen,taskbar,Size,currentDpi);
            currentDpi=ReadDpi();
            Render();
            Location=WeatherPoint(screen,taskbar,Size,currentDpi);
        }
        void Down(object sender,MouseEventArgs e) { if(e.Button!=MouseButtons.Left)return; anchor=Cursor.Position; origin=Location; dragging=false; ((Control)sender).Capture=true; }
        void MovePointer(object sender,MouseEventArgs e) {
            if(e.Button!=MouseButtons.Left)return;
            Point delta=new Point(Cursor.Position.X-anchor.X,Cursor.Position.Y-anchor.Y);
            if(Math.Abs(delta.X)+Math.Abs(delta.Y)>4)dragging=true;
            if(dragging)Location=new Point(origin.X+delta.X,origin.Y+delta.Y);
        }
        void Up(object sender,MouseEventArgs e) { ((Control)sender).Capture=false;KeepOnTop();
            if(e.Button==MouseButtons.Left && dragging && !demo)try { Location=LocalState.Clamp(Location,Size,Screen.FromPoint(Location).Bounds);LocalState.SavePosition(Location); }catch { storageWarning="位置保存失败，本次仍可拖动。"; }
            if(e.Button==MouseButtons.Left && !dragging)Details(); }
        void SwitchTheme(bool value) {
            ring=value; Render();
            if(!demo)try { LocalState.AtomicWrite(ThemePath,Encoding.UTF8.GetBytes(ring?"ring":"classic")); }
            catch { storageWarning="主题保存失败"; }
        }
        double? ApiRemaining() {
            if(deepseek==null || dsError!=null)return null;
            if(deepseek.Balances.ContainsKey("CNY"))return daily.Remaining("CNY");
            foreach(string currency in deepseek.Balances.Keys)return daily.Remaining(currency);
            return null;
        }
        internal static bool LowBalance(Reading value) {
            decimal cny;
            return value!=null && value.Balances.TryGetValue("CNY",out cny) && cny<4m;
        }
        internal static bool LowQuota(double? left) { return left<20; }
        static void DrawGauge(Graphics g,float center,double? percent,bool api,bool low) {
            Color ink=low?UsagePopup.Low:Color.White;
            var bounds=new RectangleF(center-12,4,24,24);
            using(var track=new Pen(Color.FromArgb(low?115:66,ink),2))
            using(var arc=new Pen(ink,2)) {
                g.DrawEllipse(track,bounds);
                arc.StartCap=arc.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                if(percent>=100)g.DrawEllipse(arc,bounds);
                else if(percent>0)g.DrawArc(arc,bounds,-90,(float)percent.Value*3.6f);
                if(api) {
                    using(var stream=typeof(Widget).Assembly.GetManifestResourceStream("DeepSeek.png"))
                    using(var image=Image.FromStream(stream))
                    using(var attr=new ImageAttributes()) {
                        // Preserve the logo's alpha mask and use white ink.
                        var tint=new ColorMatrix();
                        tint.Matrix40=tint.Matrix41=tint.Matrix42=1;
                        attr.SetColorMatrix(tint);
                        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(image,new Rectangle((int)center-8,8,16,16),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
                    }
                } else {
                    using(var mark=OpenAiMark.Create())
                    using(var transform=new System.Drawing.Drawing2D.Matrix(.123f,0,0,.123f,center-11.07f,16-11.07f)) {
                        mark.Transform(transform);
                        g.FillPath(Brushes.White,mark);
                    }
                }

            }
        }
        void PaintRings(Graphics g,float scale,double? left,double? balance) {
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            DrawGauge(g,19,left,false,LowQuota(left));
            DrawGauge(g,57,balance,true,balance.HasValue && LowBalance(deepseek));
            g.ResetTransform();
        }
        void Render() {
            if(dead || !IsHandleCreated)return;
            string a=(demo ? "[演示] " : "")+(codex==null ? "Codex  "+(cxError=="等待刷新" ? cxError : "未连接 · 点击详情") : codex.Compact+(cxError==null ? "" : " [过期]"));
            string b=(demo ? "[演示] " : "")+(deepseek==null ? "DeepSeek  "+(String.IsNullOrWhiteSpace(key) ? "未设置密钥" : "未连接 · 点击详情") : deepseek.Compact+(dsError==null ? "" : " [过期]"));
            int row=0,pad=0;
            float scale=currentDpi/96f;
            double? left=codex==null || cxError!=null ? null : codex.FiveHourRemaining;
            Size size=ring ? new Size((int)Math.Ceiling(76*scale),(int)Math.Ceiling(32*scale))
                           : MeasureTextBlock(currentDpi,a,b,out row,out pad);
            Size=size;
            if(!dragging)Location=LocalState.Clamp(Location,size,Screen.FromPoint(Location).Bounds);
            using(var bitmap=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb)) {
                using(var g=Graphics.FromImage(bitmap))using(var font=DisplayFont(currentDpi/96f))using(var brush=new SolidBrush(lightTheme ? Color.FromArgb(24,27,32) : Color.FromArgb(247,247,250)))using(var format=new StringFormat(StringFormat.GenericTypographic)) {
                    // Alpha=1 preserves a rectangular hit surface while remaining visually transparent.
                    g.Clear(Color.FromArgb(1,0,0,0));g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    format.FormatFlags |= StringFormatFlags.NoWrap;format.Trimming=StringTrimming.EllipsisCharacter;
                    if(ring)PaintRings(g,scale,left,ApiRemaining());
                    else {
                    g.DrawString(a,font,brush,new RectangleF(pad,pad,size.Width-2*pad,row),format);
                    if(codex!=null && codex.FiveHourRemaining.HasValue && cxError==null)
                        DrawMeter(g,font,a,pad,row,currentDpi/96f,codex.FiveHourRemaining.Value,brush.Color);
                    g.DrawString(b,font,brush,new RectangleF(pad,pad+row,size.Width-2*pad,row),format);
                    }
                }
                IntPtr screen=GetDC(IntPtr.Zero),memory=CreateCompatibleDC(screen),handle=IntPtr.Zero,previous=IntPtr.Zero;
                try { handle=bitmap.GetHbitmap(Color.FromArgb(0));previous=SelectObject(memory,handle);var pos=new NativePoint(Left,Top);var zero=new NativePoint(0,0);var dimensions=new NativeSize(size.Width,size.Height);var blend=new Blend { Op=0,Flags=0,Alpha=255,Format=1 }; if(!UpdateLayeredWindow(Handle,screen,ref pos,ref dimensions,memory,ref zero,0,ref blend,2))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
                finally { if(previous!=IntPtr.Zero)SelectObject(memory,previous);if(handle!=IntPtr.Zero)DeleteObject(handle);DeleteDC(memory);ReleaseDC(IntPtr.Zero,screen); }
            }
        }
        void ScheduleRefresh() { if(busy)refreshPending=true;else { var ignored=RefreshData(); } }
        void SelectCodex() {
            using(var dialog=new OpenFileDialog { Title="选择 Codex 程序（codex.exe）",Filter="Codex 程序|codex.exe",CheckFileExists=true }) {
                if(dialog.ShowDialog(this)==DialogResult.OK) { Providers.SelectedCodex=dialog.FileName;codex=null;cxError="等待刷新";Render();ScheduleRefresh(); }
            }
        }
        string Info(Reading value,string error) { return (value==null ? "无有效数据" : value.Details+"\r\n最后成功："+value.At.ToString("MM-dd HH:mm:ss"))+(error==null ? "" : "\r\n状态："+error+(value==null ? "" : "；以上为上次成功数据，已过期")); }
        void Details() {
            if(popup!=null && !popup.IsDisposed) { popup.Activate();return; }
            popup=new UsagePopup(currentDpi,()=>codex,()=>deepseek,daily,
                ()=>String.Join(" · ",Array.FindAll(new[]{demo?"演示":null,cxError,dsError,usageWarning,storageWarning},s=>!String.IsNullOrWhiteSpace(s))),RawDetails);
            popup.StartPosition=FormStartPosition.Manual;
            var area=Screen.FromControl(this).WorkingArea;
            int gap=currentDpi/12;
            int y=Top-gap-popup.Height;
            if(y<area.Top)y=Bottom+gap;
            popup.Location=LocalState.Clamp(new Point(Left,y),popup.Size,area);
            popup.Show(this);
        }
        void RawDetails() { MessageBox.Show(this,(demo ? "演示数据，不代表账户额度\r\n\r\n" : "")+"Codex\r\n"+Info(codex,cxError)+"\r\n\r\nDeepSeek\r\n"+Info(deepseek,dsError)+"\r\n\r\n"+(storageWarning==null ? "" : storageWarning+"\r\n")+"独立浮窗，与天气并行；不是原生 Widgets 替换。\r\n左键拖动；右键设置密钥、刷新或退出。","额度详情",MessageBoxButtons.OK,MessageBoxIcon.Information); }
        void SetKey() {
            if(demo) { MessageBox.Show(this,"演示模式不读取真实账户，请退出后正常启动。"); return; }
            using(var dialog=new Form { Text="DeepSeek 密钥（Windows 当前用户加密）",Size=new Size(440,195),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false }) {
                var label=new Label { Text="默认在本机加密保存；下次启动自动读取。",Left=12,Top=12,Width=400 };
                var input=new TextBox { Left=12,Top=42,Width=400,UseSystemPasswordChar=true };
                var save=new CheckBox { Left=12,Top=74,Width=310,Text="保存到本机（DPAPI 当前用户加密）",Checked=true };
                var ok=new Button { Text="使用",Left=330,Top=108,DialogResult=DialogResult.OK };
                dialog.Controls.AddRange(new Control[]{label,input,save,ok}); dialog.AcceptButton=ok;
                if(dialog.ShowDialog(this)==DialogResult.OK) {
                    string supplied=input.Text.Trim(); bool valid=supplied.Length>0;
                    foreach(char c in supplied) { if(Char.IsWhiteSpace(c) || Char.IsControl(c))valid=false; }
                    if(!valid) { input.Clear(); MessageBox.Show(this,"密钥不能为空或包含空白、控制字符。"); return; }
                    try { if(save.Checked)LocalState.SaveKey(supplied);else LocalState.ClearKey();storageWarning=null; }
                    catch { storageWarning="本地密钥保存或移除失败；本次仍使用输入的密钥，重启前请检查。";MessageBox.Show(this,storageWarning); }
                    key=supplied; deepseek=null; dsError="等待刷新"; Render();
                    if(busy)refreshPending=true; else { var ignored=RefreshData(); }
                }
                input.Clear();
            }
        }
        async Task RefreshData() {
            if(busy || dead)return; busy=true;
            try {
                if(demo) { codex=Data.Codex(Data.Json("{\"rateLimits\":{\"primary\":{\"usedPercent\":25,\"windowDurationMins\":300},\"secondary\":{\"usedPercent\":40,\"windowDurationMins\":10080}}}")); deepseek=Data.DeepSeek(Data.Json("{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"42.50\",\"granted_balance\":\"2.50\",\"topped_up_balance\":\"40\"}]}")); codex.FiveReset=DateTime.Now.AddMinutes(111); codex.WeekReset=DateTime.Now.AddDays(3); cxError=null; dsError=null; }
                else { await Task.WhenAll(RefreshCodex(),RefreshDeepSeek()); }
            } finally {
                busy=false; if(!dead)Render();
                if(refreshPending && !dead) { refreshPending=false; BeginInvoke(new Action(async delegate { await RefreshData(); })); }
            }
        }
        async Task RefreshCodex() { try { codex=await Providers.Codex(closing.Token); cxError=null; } catch(OperationCanceledException) { cxError="查询取消或超时"; } catch(Exception ex) { cxError=Safe(ex,"Codex"); } }
        async Task RefreshDeepSeek() {
            string requestedKey=key;
            if(String.IsNullOrWhiteSpace(requestedKey)) { dsError="尚未设置密钥（右键设置）"; return; }
            try { var value=await Providers.DeepSeek(requestedKey,closing.Token); if(requestedKey==key) { deepseek=value; dsError=null;
                try { daily.Sample(requestedKey,value.Balances); usageWarning=daily.SaveFailed?"今日用量仅保存在内存":null; }
                catch { usageWarning="今日累计记录异常"; } } }
            catch(Exception ex) { if(requestedKey==key)dsError=Safe(ex,"DeepSeek"); }
        }
        static string Safe(Exception ex,string provider) {
            if(ex is FormatException)return provider+" 返回格式无效或请求参数格式不受支持";
            if(ex is InvalidOperationException || ex is TimeoutException)return ex.Message;
            if(ex is TaskCanceledException || ex is OperationCanceledException)return provider+" 查询取消或超时";
            return provider+" 查询失败，请检查网络、代理或登录状态";
        }
    }
    static class Program {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        static void Assert(bool v,string name) { if(!v)throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
        static void Reject(Action a,string name) { bool failed=false;try{a();}catch(FormatException){failed=true;} Assert(failed,name); }
        static int SelfTest() {
            try {
                var old=Data.Json("{\"rateLimits\":{\"primary\":{\"usedPercent\":25,\"windowDurationMins\":300},\"secondary\":null}}");
                Assert(Data.Codex(old).Compact.Contains("5h 75%"),"legacy fallback, percent, null secondary");
                Assert(Data.Codex(old).FiveHourRemaining==75,"5h remaining");
                var multi=Data.Json("{\"rateLimits\":{\"primary\":{\"usedPercent\":99}},\"rateLimitsByLimitId\":{\"codex\":{\"primary\":{\"usedPercent\":0,\"windowDurationMins\":10080,\"resetsAt\":1900000000}}}}");
                var screen=new Rectangle(0,0,1920,1080);
                var gauge=new Size(152,64);
                Assert(Widget.WeatherPoint(screen,new Rectangle(0,984,1920,96),gauge,192)==new Point(164,1000),"weather alignment");
                foreach(var bar in new[]{Rectangle.Empty,new Rectangle(0,1078,1920,96),new Rectangle(-1920,1040,1920,40),new Rectangle(0,-94,1920,96),new Rectangle(0,0,48,1080)}) {
                    var pos=Widget.WeatherPoint(screen,bar,gauge,192);
                    Assert(screen.Contains(new Rectangle(pos,gauge)),"weather stays inside primary screen");
                }
                Assert(Widget.LowQuota(19.99) && !Widget.LowQuota(20) && !Widget.LowQuota(null),"5h warning threshold");
                var warningSample=new Reading();
                warningSample.Balances["USD"]=1m;
                Assert(!Widget.LowBalance(warningSample),"no RMB warning for USD");
                warningSample.Balances["CNY"]=4m;
                Assert(!Widget.LowBalance(warningSample),"4 RMB stays white");
                warningSample.Balances["CNY"]=3.99m;
                Assert(Widget.LowBalance(warningSample),"3.99 RMB warning");
                Assert(UsagePopup.QuotaColor(10)==UsagePopup.Low && UsagePopup.QuotaColor(40).G==158 &&
                    UsagePopup.QuotaColor(80).G==231 && UsagePopup.QuotaColor(30).G>83 &&
                    UsagePopup.QuotaColor(50).G<231,"Codex red orange green transitions");
                DailyUsage.Test();
                Assert(Data.Codex(multi).WeekRemaining==100 && Data.Codex(multi).WeekReset.HasValue,"weekly reset");
                Assert(!Data.Codex(multi).FiveHourRemaining.HasValue,"7d has no meter");
                Assert(Data.Codex(multi).Compact.Contains("7d 100%"),"codex bucket priority and window label");
                Reject(delegate { Data.Codex(Data.Json("{\"rateLimits\":{\"primary\":{\"usedPercent\":101}}}")); },"invalid percent rejected");
                Reject(delegate { Data.Codex(Data.Json("{\"rateLimits\":{\"primary\":{}}}")); },"missing percent rejected");
                Reject(delegate { Data.Codex(Data.Json("{\"rateLimits\":{}}")); },"missing windows rejected");
                var balance=Data.Json("{\"is_available\":false,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"0\",\"granted_balance\":\"0\",\"topped_up_balance\":\"0\"},{\"currency\":\"USD\",\"total_balance\":\"3.25\",\"granted_balance\":\"0.25\",\"topped_up_balance\":\"3\"}]}");
                var b=Data.DeepSeek(balance); Assert(b.Compact.Contains("¥0") && b.Compact.Contains("$3.25") && b.Compact.Contains("不可调用"),"multiple currency symbols and unavailable account");
                Reject(delegate { Data.DeepSeek(Data.Json("{\"is_available\":true,\"balance_infos\":[]}")); },"missing balance rejected");
                Reject(delegate { Data.DeepSeek(Data.Json("{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"abc\"}]}")); },"malformed balance rejected");
                int previousHeight=0;
                foreach(int dpi in new [] {96,144,192}) {
                    int row,pad;Size block=Widget.MeasureTextBlock(dpi,"Codex  5h 74% · 7d 56%","DeepSeek  CNY 42.5",out row,out pad);
                    Assert(block.Height==2*row+2*pad && block.Height>previousHeight,"DPI measured rows and padding "+dpi);
                    previousHeight=block.Height;
                }
                Assert(Providers.InstalledCodex(new string[0])==null,"empty discovery roots");
                string savedPath=Environment.GetEnvironmentVariable("PATH"),savedSelection=Providers.SelectedCodex;
                try {
                    Environment.SetEnvironmentVariable("PATH","");Providers.SelectedCodex=Application.ExecutablePath;
                    Assert(Providers.FindCodex()==Application.ExecutablePath,"manual selection with empty PATH");
                    Assert(Providers.InstalledCodex(new [] {Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"nonexistent-discovery-test")})==null,"missing install root safely ignored");
                } finally { Environment.SetEnvironmentVariable("PATH",savedPath);Providers.SelectedCodex=savedSelection; }
                var unknown=Data.DeepSeek(Data.Json("{\"is_available\":true,\"balance_infos\":[{\"currency\":\"EUR\",\"total_balance\":\"4\",\"granted_balance\":\"0\",\"topped_up_balance\":\"4\"}]}"));
                Assert(unknown.Compact.Contains("EUR 4"),"unknown currency keeps code");
                Assert(LocalState.Clamp(new Point(-500,2000),new Size(200,40),new Rectangle(0,0,1920,1080))==new Point(0,1040),"saved position clamped to visible monitor");
                Assert(LocalState.Clamp(new Point(-1100,-10),new Size(200,40),new Rectangle(-1920,0,1920,1080))==new Point(-1100,0),"negative-coordinate monitor positioning");
                Assert(LocalState.StartupCommand(@"C:\Program Files\QuotaWidget\QuotaWidget.exe")=="\"C:\\Program Files\\QuotaWidget\\QuotaWidget.exe\"","startup path quoted without secret arguments");
                Assert(!LocalState.ValidKey("a\rb") && !LocalState.ValidKey("a b") && LocalState.ValidKey("dummy-test-key"),"key whitespace rejected");
                var now=new DateTime(2026,12,22,10,0,0);
                Assert(UsagePopup.Reset(now.AddMinutes(61),false,now)=="1 小时 1 分钟后重置","relative 5h reset");
                Assert(UsagePopup.Reset(now.AddDays(2),true,now)=="12月24日 10:00 重置","local 7d reset");
                Assert(UsagePopup.Reset(null,false,now)=="重置时间 --" && UsagePopup.Reset(now,false,now)=="等待刷新","unknown or elapsed reset");
                Console.WriteLine("All checks passed."); return 0;
            } catch(Exception ex) { Console.WriteLine(ex.Message); return 1; }
        }
        static int PersistenceTest() {
            // Explicit test only: dummy material stays under bin; never touches actual LocalState.Root or Run key.
            string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dpapi-test-"+Guid.NewGuid().ToString("N"));
            string file=Path.Combine(folder,"dummy.key");
            try {
                const string dummy="quota-widget-dummy-not-a-real-key";
                byte[] encrypted=LocalState.Protect(dummy);
                Assert(LocalState.Unprotect(encrypted)==dummy,"DPAPI CurrentUser dummy roundtrip");
                bool rejected=false;try { LocalState.Unprotect(new byte[] {0,1,2,3}); }catch(CryptographicException) { rejected=true; }
                Assert(rejected,"damaged ciphertext rejected");
                LocalState.AtomicWrite(file,encrypted);LocalState.AtomicWrite(file,encrypted);
                Assert(LocalState.Unprotect(File.ReadAllBytes(file))==dummy,"atomic encrypted file save and replace in bin fixture");
                return 0;
            }catch(Exception ex) { Console.WriteLine("Persistence test failed ("+ex.GetType().Name+"). No real key or startup setting was accessed.");return 1; }
            finally { try { if(File.Exists(file))File.Delete(file);if(Directory.Exists(folder))Directory.Delete(folder); }catch { Console.WriteLine("Dummy fixture cleanup failed; only bin test material may remain."); } }
        }
        [STAThread] static int Main(string[] args) {
            bool diagnostic=false;foreach(string arg in args)if(arg=="--self-test" || arg=="--test-persistence" || arg.StartsWith("--probe-codex") || arg=="--enable-startup" || arg=="--disable-startup" || arg=="--startup-status")diagnostic=true;
            if(diagnostic)
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)) { AutoFlush=true });
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            if(Array.IndexOf(args,"--self-test")>=0)return SelfTest();
            if(Array.IndexOf(args,"--test-persistence")>=0)return PersistenceTest();
            if(Array.IndexOf(args,"--enable-startup")>=0 || Array.IndexOf(args,"--disable-startup")>=0 || Array.IndexOf(args,"--startup-status")>=0) {
                try {
                    if(Array.IndexOf(args,"--enable-startup")>=0)LocalState.SetStartup(true);
                    else if(Array.IndexOf(args,"--disable-startup")>=0)LocalState.SetStartup(false);
                    Console.WriteLine(LocalState.StartupEnabled() ? "QuotaWidget startup: enabled" : "QuotaWidget startup: disabled (or conflicting foreign entry left unchanged)");return 0;
                }catch(InvalidOperationException ex) { Console.WriteLine(ex.Message);return 1; }catch { Console.WriteLine("QuotaWidget startup setting failed; check current user permissions.");return 1; }
            }
            if(Array.IndexOf(args,"--probe-codex")>=0 || Array.IndexOf(args,"--probe-codex-no-path")>=0) {
                try { if(Array.IndexOf(args,"--probe-codex-no-path")>=0)Environment.SetEnvironmentVariable("PATH","");var r=Providers.Codex(CancellationToken.None).GetAwaiter().GetResult(); Console.WriteLine(r.Compact); return 0; }
                catch(Exception ex) { Console.WriteLine(ex is InvalidOperationException || ex is TimeoutException || ex is FormatException ? ex.Message : "Codex 连接失败，请检查网络和 CLI 登录（"+ex.GetType().Name+"，HRESULT "+ex.HResult.ToString("X8")+"）"); return 1; }
            }
            try { if(!SetProcessDpiAwarenessContext(new IntPtr(-4)))SetProcessDPIAware(); } catch(EntryPointNotFoundException) { SetProcessDPIAware(); }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            bool demo=Array.IndexOf(args,"--demo")>=0 || Array.IndexOf(args,"--smoke-test")>=0;
            if(demo) { Application.Run(new Widget(true,Array.IndexOf(args,"--smoke-test")>=0));return 0; }
            bool created;
            using(var single=new Mutex(true,@"Local\QuotaWidget.SingleInstance.v1",out created)) {
                if(!created) { MessageBox.Show("额度小条已在运行。请从托盘退出已有新版后再启动；为保护内存密钥，程序不会强制替换旧窗口。","额度小条");return 0; }
                try { Application.Run(new Widget(false,false)); }finally { single.ReleaseMutex(); }
            }
            return 0;
        }
    }
}
