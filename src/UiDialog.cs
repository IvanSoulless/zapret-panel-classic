using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Native confirmations keep the action behind a trusted Windows control.
internal static class UiDialog {
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 internal static DialogResult Show(Control owner,string message,string title,MessageBoxButtons kind,MessageBoxIcon icon,MessageBoxDefaultButton choice=MessageBoxDefaultButton.Button1){
  bool dark=owner.BackColor.GetBrightness()<.53;
  var bg=dark?Color.FromArgb(9,9,11):Color.FromArgb(244,244,247);
  var surface=dark?Color.FromArgb(24,24,27):Color.White;
  var ink=dark?Color.FromArgb(238,237,244):Color.FromArgb(32,34,44);
  var stroke=dark?Color.FromArgb(39,39,42):Color.FromArgb(217,220,232);
  var accent=dark?Color.FromArgb(165,180,252):Color.FromArgb(80,92,178);
  bool yes=kind==MessageBoxButtons.YesNo;
  using(var f=new Form{Text="Zapret Panel",FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
   ShowInTaskbar=false,ShowIcon=false,MinimizeBox=false,MaximizeBox=false,BackColor=bg,ForeColor=ink,
   AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Font=new Font("Segoe UI",10)}){
   f.HandleCreated+=(s,e)=>{int enabled=dark?1:0;try{DwmSetWindowAttribute(f.Handle,20,ref enabled,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};
   var card=new RoundedCard{Dock=DockStyle.Fill,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,BackColor=surface,Padding=new Padding(20),ColumnCount=1,RowCount=3};
   f.Padding=new Padding(12);f.Controls.Add(card);
   var heading=new Label{Text=title,AutoSize=true,MaximumSize=new Size(440,0),Font=new Font("Segoe UI Semibold",13),Margin=new Padding(0,0,0,8)};
   var body=new Label{Text=message,AutoSize=true,MaximumSize=new Size(440,0),MinimumSize=new Size(305,0),Margin=new Padding(0,0,0,14)};
   card.Controls.Add(heading);card.Controls.Add(body);
   var buttons=new FlowLayoutPanel{AutoSize=true,Anchor=AnchorStyles.Right,WrapContents=false,Margin=new Padding(0)};
   Func<string,DialogResult,bool,Button> button=(label,result,highlight)=>{
    var b=new QuietButton{Text=label,DialogResult=result,AutoSize=true,MinimumSize=new Size(90,36),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
     BackColor=highlight?accent:surface,ForeColor=highlight?(dark?Color.FromArgb(25,26,52):Color.White):ink,Edge=stroke};
    b.FlatAppearance.BorderColor=stroke;return b;
   };
   if(yes){
    var no=button("Отмена",DialogResult.No,false);var proceed=button("Продолжить",DialogResult.Yes,true);
    buttons.Controls.Add(no);buttons.Controls.Add(proceed);f.CancelButton=no;f.AcceptButton=choice==MessageBoxDefaultButton.Button2?no:proceed;
    f.Shown+=(s,e)=>f.ActiveControl=f.AcceptButton as Control;
   }else{
    var ok=button("Понятно",DialogResult.OK,true);buttons.Controls.Add(ok);f.AcceptButton=f.CancelButton=ok;
   }
   card.Controls.Add(buttons);return f.ShowDialog(owner.FindForm()??owner);
  }
 }
}

internal sealed class PanelMenuColors : ProfessionalColorTable {
 readonly Color bg,pick,edge;
 internal PanelMenuColors(Color bg,Color pick,Color edge){this.bg=bg;this.pick=pick;this.edge=edge;UseSystemColors=false;}
 public override Color ToolStripDropDownBackground{get{return bg;}}
 public override Color MenuBorder{get{return edge;}}
 public override Color MenuItemSelected{get{return pick;}}
 public override Color MenuItemBorder{get{return pick;}}
 public override Color ImageMarginGradientBegin{get{return bg;}}
 public override Color ImageMarginGradientMiddle{get{return bg;}}
 public override Color ImageMarginGradientEnd{get{return bg;}}
 public override Color SeparatorDark{get{return edge;}}
 public override Color SeparatorLight{get{return bg;}}
}
