namespace CharacterBridge {
public sealed class YvonneModule : RoleModule {
 public override void Configure(Profile profile){
  var sliders=profile.art?.role?.soft;
  if(sliders==null)return;
  foreach(var slider in sliders)if(slider.id=="chest"&&slider.prefix=="Chest_"){
   slider.spring=new RoleSettings.SpringControls{response=2.5f,frequency=3.4f,damping=.45f,
    threshold=0,acceleration=18,travelMM=48,section="Chest",label="胸部物理"};
  }
 }
}
}
