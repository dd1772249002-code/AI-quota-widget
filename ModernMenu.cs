using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuotaWidget {
    sealed class ModernMenu : ToolStripRenderer {
        static readonly string[] Icons={"\uE790","\uE72C","\uE946","","\uE8D7","\uE8B7","\uE7E8","","\uE80F","\uE7B3","\uE8BB"};
        readonly Color surface,ink,edge,hover,accent;
        readonly float scale;
        int Px(int n) { return (int)Math.Round(n*scale); }
        ModernMenu(bool light,int dpi) {
            scale=Math.Max(96,dpi)/96f;
            surface=light?Color.FromArgb(251,251,252):Color.FromArgb(34,34,36);
            ink=light?Color.FromArgb(28,28,30):Color.FromArgb(246,246,248);
            edge=light?Color.FromArgb(219,219,223):Color.FromArgb(65,65,69);
            hover=light?Color.FromArgb(236,236,239):Color.FromArgb(54,54,58);
            accent=light?Color.FromArgb(0,98,168):Color.FromArgb(114,199,255);
        }
        public static void Style(ContextMenuStrip menu,bool light,int dpi) {
            new ModernMenu(light,dpi).Setup(menu,true);
        }
        void Setup(ToolStripDropDown drop,bool root) {
            drop.Renderer=this; drop.BackColor=surface; drop.ForeColor=ink;
            var list=drop as ToolStripDropDownMenu;
            if(list!=null) { list.ShowCheckMargin=false; list.ShowImageMargin=false; }
            var font=new Font("Microsoft YaHei UI",13*scale,FontStyle.Regular,GraphicsUnit.Pixel);
            drop.Font=font; drop.Disposed+=delegate { font.Dispose(); };
            drop.MinimumSize=new Size(Px(root?204:173),0);
            drop.Padding=new Padding(Px(4),Px(5),Px(4),Px(5));
            foreach(ToolStripItem item in drop.Items) {
                item.AutoSize=false; item.Margin=Padding.Empty; item.Padding=Padding.Empty;
                item.Size=new Size(Px(root?196:165),Px(item is ToolStripSeparator?9:33));
                var mi=item as ToolStripMenuItem;
                if(mi!=null && mi.HasDropDownItems)Setup(mi.DropDown,false);
            }
            drop.SizeChanged+=delegate {
                if(drop.Width<Px(20)||drop.Height<Px(20))return;
                using(var path=Rounded(new Rectangle(0,0,drop.Width,drop.Height),Px(9)))
                    drop.Region=new Region(path);
            };
            drop.PerformLayout();
        }
        static GraphicsPath Rounded(Rectangle r,int radius) {
            int d=radius*2;
            var p=new GraphicsPath();
            p.AddArc(r.Left,r.Top,d,d,180,90); p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            p.CloseFigure(); return p;
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(surface); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Rounded(new Rectangle(0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1),Px(9)))
            using(var pen=new Pen(edge))e.Graphics.DrawPath(pen,path);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
            var item=e.Item as ToolStripMenuItem;
            if(item==null)return;
            int w=item.Width,h=item.Height;
            if(item.Enabled && (item.Selected||item.Pressed)) {
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var shape=Rounded(new Rectangle(0,1,w-1,h-2),Px(5)))
                using(var b=new SolidBrush(hover))e.Graphics.FillPath(b,shape);
            }
            int i=item.Owner.Items.IndexOf(item);
            string glyph=item.Checked?"\uE73E":item.Owner is ContextMenuStrip && i>=0 && i<Icons.Length?Icons[i]:"";
            using(var font=new Font("Segoe MDL2 Assets",14*scale,FontStyle.Regular,GraphicsUnit.Pixel)) {
                var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding;
                Color color=item.Enabled?ink:SystemColors.GrayText;
                TextRenderer.DrawText(e.Graphics,glyph,font,new Rectangle(0,0,Px(36),h),item.Checked?accent:color,flags);
                if(item.HasDropDownItems)TextRenderer.DrawText(e.Graphics,"\uE76C",font,new Rectangle(w-Px(30),0,Px(26),h),color,flags);
            }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
            var rect=new Rectangle(Px(37),0,e.Item.Width-Px(65),e.Item.Height);
            TextRenderer.DrawText(e.Graphics,e.Text,e.Item.Font,rect,e.Item.Enabled?ink:SystemColors.GrayText,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
            using(var p=new Pen(edge))e.Graphics.DrawLine(p,Px(7),e.Item.Height/2,e.Item.Width-Px(7),e.Item.Height/2);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) {}
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) {}
    }
}
