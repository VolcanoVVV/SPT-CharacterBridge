using System;
namespace CharacterBridge.API {
 public struct Expression {
  public readonly string Name;
  public float Weight;
  internal Expression(string name,float value){Name=name;Weight=value;}
 }
 public struct Vowels {
  public float A,I,U,E,O;
 }
 public enum PlaybackStage {Started,Playing,Stopped}
 public struct Playback {
  public readonly int Action;
  public readonly PlaybackStage Stage;
  public readonly float Seconds;
  internal Playback(int action,PlaybackStage stage,float seconds){Action=action;Stage=stage;Seconds=seconds;}
 }
 public static partial class Foundation {
  static readonly Channel<Expression> Expressions=new Channel<Expression>(v=>v.Weight>=-1&&v.Weight<=1);
  static readonly Channel<Vowels> Voices=new Channel<Vowels>(v=>In(v.A,1)&&In(v.I,1)&&In(v.U,1)&&In(v.E,1)&&In(v.O,1));
  static readonly Channel<Playback> PlaybackEvents=new Channel<Playback>(v=>true);
  public static IDisposable OnExpression(string id,Adjust<Expression> handler)=>Expressions.Add(id,handler);
  public static IDisposable OnVowels(string id,Adjust<Vowels> handler)=>Voices.Add(id,handler);
  public static IDisposable OnPlayback(string id,Action<Actor,Playback> handler){
   if(handler==null)throw new ArgumentNullException(nameof(handler));
   return PlaybackEvents.Add(id,(Actor a,ref Playback p)=>handler(a,p));
  }
  internal static bool HasExpressions(string id)=>Expressions.Has(id);
  internal static bool Morph(Actor a,ref Expression v)=>Expressions.Apply(a,ref v);
  internal static bool Voice(Actor a,ref Vowels v)=>Voices.Apply(a,ref v);
  internal static void Advance(Actor actor,ref int previous,int next,float seconds){
   if(previous!=next&&previous!=0){
    var stopped=new Playback(previous,PlaybackStage.Stopped,0);
    PlaybackEvents.Apply(actor,ref stopped);
   }
   if(next!=0){
    var state=new Playback(next,previous==next?PlaybackStage.Playing:PlaybackStage.Started,seconds);
    PlaybackEvents.Apply(actor,ref state);
   }
   previous=next;
  }
 }
}
