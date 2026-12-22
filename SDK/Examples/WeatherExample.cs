using System;
using CharacterBridge.API;

// 在受信任的本地插件中创建，卸载时释放。每个镜头都可能触发，禁止在此累计时间。
public sealed class WeatherExample:IDisposable {
 readonly IDisposable token;
 public WeatherExample(string role){token=Foundation.OnEnvironment(role,Adjust);}
 static void Adjust(Actor actor,ref EnvironmentResponse response){
  var frame=response.Frame;
  if(!frame.ShaderEnabled)return;
  // 示例画风保留近景饱和度，减轻室内雾化。
  if(frame.DistanceMeters<12)response.FarMix=0;
  response.FogMix*=1-.25f*frame.Enclosure;
  // 地面积雪和角色积雪互相独立。降低该画风的积雪响应。
  response.SnowCover*=.8f;
 }
 public void Dispose()=>token.Dispose();
}
