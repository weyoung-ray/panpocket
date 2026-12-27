using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

class WindowTest {
 [STAThread] static void Main(){
  Application.EnableVisualStyles();
  var app=Assembly.LoadFrom("PanPocket.exe");
  var area=Screen.FromPoint(Cursor.Position).WorkingArea;
  using(var form=(Form)Activator.CreateInstance(app.GetType("Pocket",true))){
   // Inspect the first display synchronously, before WebView2's posted Shown event.
   form.Show();
   var b=form.Bounds;
   if(!area.Contains(b)||Math.Abs((b.Left-area.Left)-(area.Right-b.Right))>1||
      Math.Abs((b.Top-area.Top)-(area.Bottom-b.Bottom))>1)
    throw new Exception("Window "+b+" not centered in "+area);
   Console.WriteLine("Startup window centered: "+b+" in "+area);
   form.Location=area.Location;
   form.Hide();
   form.Show();
   if(form.Location!=area.Location)throw new Exception("Restore moved the window");
   Console.WriteLine("Window restore preserved manual position");
  }
 }
}
