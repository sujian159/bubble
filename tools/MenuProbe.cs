using System;using System.Windows.Automation;
class MP{ static void Main(){
 var root=AutomationElement.RootElement;
 var cond=new PropertyCondition(AutomationElement.ClassNameProperty,"#32768");
 var menus=root.FindAll(TreeScope.Children,cond);
 foreach(AutomationElement m in menus){
   var r=m.Current.BoundingRectangle;
   Console.WriteLine("MENU "+r.X+","+r.Y+" "+r.Width+"x"+r.Height);
   foreach(AutomationElement it in m.FindAll(TreeScope.Descendants, Condition.TrueCondition)){
     try{ var b=it.Current.BoundingRectangle; Console.WriteLine("  ["+it.Current.ControlType.ProgrammaticName+"] "+it.Current.Name+" @("+(int)(b.X+b.Width/2)+","+(int)(b.Y+b.Height/2)+")"); }catch{}
   }
 }
}}
