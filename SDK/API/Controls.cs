using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace CharacterBridge.API {
 public static partial class Foundation {
  internal static readonly Dictionary<string,Control> Controls=new Dictionary<string,Control>(StringComparer.OrdinalIgnoreCase);
  internal static int Revision {get;private set;}
  internal sealed class Control:IDisposable {
   internal string Id,Role,Key,Group,Title;
   internal string[] Choices;
   internal float Min,Max;
   internal object Initial;
   internal Action<object> Changed;
   bool updating;
   internal void Apply(object value){
    if(updating||Changed==null)return;
    updating=true;
    try{
     if(value is float f&&!(f>=Min&&f<=Max))throw new ArgumentOutOfRangeException();
     if(Choices!=null&&Array.IndexOf(Choices,(string)value)<0)throw new ArgumentOutOfRangeException();
     Changed(value);
    }catch(Exception ex){Dispose();Fault("CB802 "+Id+" 控件已隔离 "+ex.GetType().Name);}
    finally{updating=false;}
   }
   public void Dispose(){
    if(Changed==null)return;
    Changed=null;Controls.Remove(Id);Revision++;
   }
  }
  static IDisposable Register<T>(string role,string key,string group,string title,T initial,Action<T> changed,float min=0,float max=1,string[] choices=null){
   if(!Regex.IsMatch(role??"",@"\A[A-Za-z0-9_-]{1,64}\z")||!Regex.IsMatch(key??"",@"\A[A-Za-z0-9_.-]{1,64}\z")||changed==null||
      !Label(group)||!Label(title))throw new ArgumentException("控件编号、标题或回调无效");
   string id=role+"/"+key;
   if(Controls.ContainsKey(id)||Controls.Count>=512)throw new InvalidOperationException("控件重复或数量超限 "+id);
   var control=new Control{Id=id,Role=role,Key=key,Group=group,Title=title,Initial=initial,Min=min,Max=max,Choices=choices,Changed=x=>changed((T)x)};
   Controls.Add(id,control);Revision++;return control;
  }
  static bool Label(string text)=>!string.IsNullOrWhiteSpace(text)&&text.Length<=64&&!Regex.IsMatch(text,@"[●<>\p{Cc}]");
  public static IDisposable Slider(string role,string key,string group,string title,float min,float max,float initial,Action<float> changed){
   if(!(min<max&&min>=-1e6f&&max<=1e6f&&initial>=min&&initial<=max))throw new ArgumentOutOfRangeException();
   return Register(role,key,group,title,initial,changed,min,max);
  }
  public static IDisposable Toggle(string role,string key,string group,string title,bool initial,Action<bool> changed)
   =>Register(role,key,group,title,initial,changed);
  public static IDisposable Choice(string role,string key,string group,string title,string[] options,string initial,Action<string> changed){
   if(options==null||options.Length<2||options.Length>32||Array.IndexOf(options,initial)<0||
      !Array.TrueForAll(options,Label)||new HashSet<string>(options).Count!=options.Length)throw new ArgumentException("选项列表无效");
   return Register(role,key,group,title,initial,changed,choices:(string[])options.Clone());
  }
 }
}
