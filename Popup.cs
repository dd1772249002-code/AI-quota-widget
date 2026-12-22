using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuotaWidget {
    sealed class UsagePopup : Form {
        readonly Func<Reading> codex, deepseek;
        readonly DailyUsage daily;
        readonly Func<string> warning;
        readonly float zoom;
        readonly Timer pulse = new Timer { Interval=1000 };
        const int W=340;
        readonly Color ink=Color.FromArgb(246,246,248), muted=Color.FromArgb(177,177,185);
        static GraphicsPath Round(float x,float y,float width,float height,float radius) {
            float d=radius*2;
            var p=new GraphicsPath();
            p.AddArc(x,y,d,d,180,90); p.AddArc(x+width-d,y,d,d,270,90);
            p.AddArc(x+width-d,y+height-d,d,d,0,90); p.AddArc(x,y+height-d,d,d,90,90);
            p.CloseFigure(); return p;
        }
        public UsagePopup(int dpi, Func<Reading> codex, Func<Reading> deepseek, DailyUsage daily, Func<string> warning, Action details) {
            this.codex=codex; this.deepseek=deepseek; this.daily=daily; this.warning=warning;
            zoom=dpi/96f;
            AutoScaleMode=AutoScaleMode.None; FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual; ShowInTaskbar=false; TopMost=true;
            DoubleBuffered=true; BackColor=Color.Black;
            var ds=deepseek();
            int count=ds==null || ds.Balances==null ? 1 : Math.Max(1,ds.Balances.Count);
            ClientSize=new Size((int)Math.Ceiling(W*zoom),(int)Math.Ceiling((268+count*56)*zoom));
            using(var path=Round(0,0,Width,Height,18*zoom)) Region=new Region(path);
            var more=new Button { Text="完整详情  ›", FlatStyle=FlatStyle.Flat, ForeColor=muted,
                Bounds=new Rectangle((int)(207*zoom),(int)(11*zoom),(int)(85*zoom),(int)(30*zoom)),
                Font=new Font("Microsoft YaHei UI",12*zoom,FontStyle.Regular,GraphicsUnit.Pixel), Cursor=Cursors.Hand };
            more.FlatAppearance.BorderSize=0;
            more.BackColor=Color.Black;
            more.FlatAppearance.MouseOverBackColor=Color.FromArgb(35,35,37);
            more.FlatAppearance.MouseDownBackColor=Color.FromArgb(53,53,57);
            more.Click+=delegate { Close(); details(); }; Controls.Add(more);
            var close=new Button { AccessibleName="关闭详情", FlatStyle=FlatStyle.Flat,
                Bounds=new Rectangle((int)(296*zoom),(int)(11*zoom),(int)(30*zoom),(int)(30*zoom)),
                BackColor=Color.Black, Cursor=Cursors.Hand };
            close.FlatAppearance.BorderSize=0;
            close.FlatAppearance.MouseOverBackColor=more.FlatAppearance.MouseOverBackColor;
            close.FlatAppearance.MouseDownBackColor=more.FlatAppearance.MouseDownBackColor;
            close.Paint+=delegate(object sender,PaintEventArgs e) {
                float c=close.Width/2f, r=4.5f*zoom;
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(muted,1.5f*zoom)) {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    e.Graphics.DrawLine(pen,c-r,c-r,c+r,c+r);
                    e.Graphics.DrawLine(pen,c-r,c+r,c+r,c-r);
                }
            };
            close.Click+=delegate { Close(); }; Controls.Add(close);
            Deactivate+=delegate { if(!Disposing && !IsDisposed && Visible)Close(); };
            KeyPreview=true; KeyDown+=delegate(object sender,KeyEventArgs e){ if(e.KeyCode==Keys.Escape)Close(); };
            pulse.Tick+=delegate { Invalidate(); }; pulse.Start();
        }
        protected override void Dispose(bool disposing) {
            if(disposing)pulse.Dispose(); base.Dispose(disposing);
        }
        static void Label(Graphics g,string value,float x,float y,float w,float size,Color color,bool strong=false,bool right=false) {
            using(var f=new Font(strong?"Segoe UI Semibold":"Microsoft YaHei UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(color))
            using(var fmt=new StringFormat { Alignment=right?StringAlignment.Far:StringAlignment.Near,LineAlignment=StringAlignment.Center,
                    FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter })
                g.DrawString(value,f,b,new RectangleF(x,y,w,24),fmt);
        }
        static void Bar(Graphics g,int y,double fraction,Color color) {
            using(var path=Round(20,y,W-40,7,3.5f))
            using(var track=new SolidBrush(Color.FromArgb(48,48,51)))
            using(var active=new SolidBrush(color)) {
                g.FillPath(track,path);
                float width=(float)Math.Max(0,Math.Min(1,fraction))*(W-40);
                if(width<=0)return;
                var old=g.Save();
                g.SetClip(new RectangleF(20,y,width,7),CombineMode.Intersect);
                using(var fill=Round(20,y,Math.Max(7,width),7,3.5f))g.FillPath(active,fill);
                g.Restore(old);
            }
        }
        internal static string Reset(DateTime? reset,bool week,DateTime now) {
            if(!reset.HasValue)return "重置时间 --";
            if(reset.Value<=now)return "等待刷新";
            if(week)return reset.Value.ToString("MM月dd日 HH:mm")+" 重置";
            int mins=(int)Math.Ceiling((reset.Value-now).TotalMinutes);
            return (mins>=60?mins/60+" 小时 ":"")+mins%60+" 分钟后重置";
        }
        internal static readonly Color Low=Color.FromArgb(255,83,89);
        internal static Color QuotaColor(double? left) {
            if(!left.HasValue)return Color.Silver;
            Color green=Color.FromArgb(102,231,162), orange=Color.FromArgb(255,158,62);
            if(left>=60)return green;
            if(left<=20)return Low;
            Color a=left>=40?orange:Low, b=left>=40?green:orange;
            double t=(left.Value-(left>=40?40:20))/20;
            return Color.FromArgb((int)Math.Round(a.R+(b.R-a.R)*t),
                (int)Math.Round(a.G+(b.G-a.G)*t),(int)Math.Round(a.B+(b.B-a.B)*t));
        }
        void WindowRow(Graphics g,int y,bool week,double? left,DateTime? reset) {
            Color color=QuotaColor(left);
            Label(g,week?"7d":"5h",18,y,32,14,ink,true);
            Label(g,left.HasValue?left.Value.ToString("0.#")+"%":"--",52,y,80,16,color,true);
            Label(g,Reset(reset,week,DateTime.Now),132,y,190,12,muted,false,true);
            Bar(g,y+30,left.GetValueOrDefault()/100,color);
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            var g=e.Graphics;
            g.ScaleTransform(zoom,zoom); g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
            using(var edge=Round(.5f,.5f,Width/zoom-1,Height/zoom-1,18))
            using(var pen=new Pen(Color.FromArgb(56,56,60)))g.DrawPath(pen,edge);
            Label(g,"Codex",17,14,90,19,ink,true);
            Label(g,"剩余额度",89,16,110,12,muted);
            var cx=codex();
            WindowRow(g,50,false,cx==null?null:cx.FiveHourRemaining,cx==null?null:cx.FiveReset);
            WindowRow(g,102,true,cx==null?null:cx.WeekRemaining,cx==null?null:cx.WeekReset);
            using(var line=new Pen(Color.FromArgb(44,44,47)))g.DrawLine(line,20,160,W-20,160);
            Label(g,"DeepSeek",17,172,115,18,ink,true);
            Label(g,"今日累计使用（估算）",140,174,186,12,muted,false,true);
            var ds=deepseek();
            int y=205;
            var blue=Color.FromArgb(122,175,255);
            if(ds!=null && ds.Balances!=null)foreach(var item in ds.Balances) {
                if(y+40>Height/zoom-62)break;
                decimal spent=daily.Spent(item.Key), total=spent+Math.Max(0,item.Value);
                string unit=item.Key=="CNY"?"¥":item.Key=="USD"?"$":item.Key+" ";
                Label(g,unit+spent.ToString("0.00##"),18,y,144,16,blue,true);
                Label(g,"余额  "+unit+item.Value.ToString("0.00##"),162,y,160,13,muted,false,true);
                Bar(g,y+30,total>0?(double)(spent/total):0,blue); y+=56;
            }
            if(y==205) { Label(g,"--",18,y,120,16,muted); Bar(g,y+30,0,blue); }
            string message=warning();
            bool ok=String.IsNullOrWhiteSpace(message);
            Label(g,ok?"按今日采样的余额降幅累计，充值不计入支出":message,17,Height/zoom-58,W-34,11.5f,
                ok?muted:Color.FromArgb(255,160,127));
            Label(g,"右键点击浮窗可打开设置",17,Height/zoom-38,W-34,11,Color.FromArgb(147,147,156));
        }
    }
}
