using System;
using BepInEx;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
namespace CharacterBridge.FikaSync {
[BepInPlugin("com.volcano.characterbridge.fika","Volcano-CharacterBridge Fika",BridgeRelease.Version)]
[BepInDependency("com.fika.core","2.4.2")]
[BepInDependency("com.volcano.characterbridge",BridgeRelease.Version)]
public sealed partial class Relay:BaseUnityPlugin {
 IFikaNetworkManager net;
 void Awake(){
  FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(Connected);
  FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(Disconnected);
 }
 void Connected(FikaNetworkManagerCreatedEvent e){
  if(ReferenceEquals(net,e.Manager))return;
  Clear();net=e.Manager;
  try{SetupBody();}catch(Exception e1){Logger.LogWarning("Body relay disabled: "+e1.Message);}
  Logger.LogInfo("CharacterBridge body v1 "+net.GetType().Name);
 }
 void Update(){
  try{PollBodies();}catch(Exception ex){ResetRoom();registeredBody=false;Logger.LogWarning("Body relay paused: "+ex.Message);}
 }
 void Disconnected(FikaNetworkManagerDestroyedEvent e)=>Clear();
 void Clear(){
  ResetRoom();registeredBody=false;epoch=0;
  var previous=net;net=null;
  if(previous!=null)try{previous.UnregisterPacket<BodyV1>();}catch(Exception ex){Logger.LogWarning(ex.Message);}
 }
 void OnDestroy(){
  FikaEventDispatcher.UnsubscribeEvent<FikaNetworkManagerCreatedEvent>(Connected);
  FikaEventDispatcher.UnsubscribeEvent<FikaNetworkManagerDestroyedEvent>(Disconnected);
  Clear();
 }
}
}
