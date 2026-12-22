using System;
using System.Collections.Generic;
using UnityEngine;
using CharacterBridge;

namespace CharacterBridge {
// PMX v1.4, bind axes: +Z front, -X left. All dimensions are in metres.
// A bit represents a movable surface, never a layer in the physics world.
internal static class DaniyaContacts {
 const int Fringe=1,Side=2,Hair=4,Jewels=8,Toy=16,Cuff=32,Tape=64,Coat=128,Hem=256;
 public static MotionContacts Build(Rig rig,Dictionary<string,Transform> map){
  var c=new MotionContacts(rig);
  Transform B(int id)=>map["aux_"+id.ToString("000")];
  Vector3 P(int id)=>c.Rest(B(id));
  Vector3 V(float x,float y,float z)=>new Vector3(x,y,z)*.001f;
  void Region(int mask,string bone,Vector3 p,Vector3 q,float mm,int tier=1)
   =>c.Capsule(mask,map[bone],p,map[bone],q,mm*.001f,tier);
  void Limb(int mask,string a,string b,float mm,int tier=1)
   =>c.Capsule(mask,map[a],c.Rest(map[a]),map[b],c.Rest(map[b]),mm*.001f,tier);
  void Edge(int mask,int from,int to,float mm,int tier=1)
   =>c.Capsule(mask,B(from),P(from),B(to),P(to),mm*.001f,tier);
  const int Bow=512;
  // Ribbon tails have their own clearance, separate from the large torso capsule.
  foreach(int x in new[]{-1,1}){
   Region(Bow,"spine_05",V(x*77,1310,12),V(x*85,1284,29),24);
   Region(Bow,"spine_05",V(x*96,1304,5),V(x*103,1282,17),18);
   Region(Tape,"spine_05",V(x*23,1230,52),V(x*38,1184,43),32);
   Region(Hair|Bow,"upperarm"+(x<0?"_l":"_r"),V(x*151,1291,-47),V(x*217,1249,-64),64);
   // Keep the short curls on the outside, without steering them through the neck.
   Region(Side,"upperarm"+(x<0?"_l":"_r"),V(x*157,1293,-46),V(x*218,1250,-63),55);
   Region(Side|Hair,"spine_05",V(x*121,1302,-39),V(x*145,1286,-45),34);
  }
  const int locks=Fringe|Side|Hair|Tape;
  const int trunk=Side|Hair|Jewels|Toy|Cuff|Tape|Coat;
  const int legs=Hem|Coat|Tape|Cuff|Hair|Toy|Jewels;
  Region(locks|Cuff,"head",V(0,1507,-31),V(0,1579,-37),77);
  Region(Fringe|Side|Cuff,"head",V(-24,1496,1),V(24,1496,1),43);
  Region(Fringe|Side|Cuff,"head",V(0,1482,43),V(0,1497,46),10,2);
  Region(locks|Cuff,"neck_01",V(0,1384,-51),V(0,1458,-37),47);
  Region(trunk,"spine_05",V(0,1209,-19),V(0,1321,-39),90);
  Region(trunk,"spine_03",V(0,1115,-4),V(0,1183,-7),78);
  Region(trunk,"spine_01",V(0,1044,-7),V(0,1104,-7),82);
  Region(trunk,"pelvis",V(-43,980,-20),V(43,980,-20),89);
  Region(Hair|Tape|Cuff,"spine_05",V(0,1190,-89),V(0,1345,-89),43,2);
  foreach(string side in new[]{"_l","_r"}){
   int x=side=="_l"?-1:1;
   Region(trunk,"spine_05",V(x*45,1224,28),V(x*43,1271,21),60);
   Limb(locks|Cuff,"clavicle"+side,"upperarm"+side,42);
   Limb(trunk|Fringe,"upperarm"+side,"lowerarm"+side,39);
   Limb(trunk|Fringe,"lowerarm"+side,"hand"+side,31);
   Limb(trunk|Fringe,"hand"+side,"middle_01"+side,29);
   Limb(trunk|Fringe,"middle_01"+side,"middle_03"+side,19,2);
   Limb(legs,"thigh"+side,"calf"+side,71);
   Limb(legs,"calf"+side,"foot"+side,45,2);
   Region(legs,"thigh"+side,V(x*80,931,-31),V(x*81,798,-26),84,2);
  }
  // Front pleats follow the actual deforming panel, including during a hip turn.
  foreach(int col in new[]{0,1,15,14,2}){
   int k=185+col;
   Edge(Jewels|Toy|Cuff,k,k+64,13);
   Edge(Jewels|Toy|Cuff,k+64,k+128,16);
   Edge(Toy|Cuff,k+128,k+176,16,2);
  }
  foreach(int col in new[]{6,7,8,9,10})Edge(Hair|Tape,185+col,185+col+144,20,2);
  // The plush has an offset head, trunk and legs sharing one attachment.
  // Other surfaces can slide around the plush after its own body contacts.
  Edge(Cuff|Hair|Tape,391,400,34,3);
  Edge(Cuff|Hair|Tape,400,401,32,3);
  Edge(Cuff|Hair|Tape,391,392,30,3);
  c.Ornament("Toy",Toy,B(391),new[]{B(400),B(391),B(392),B(398)},
   new[]{V(78,1176,65),V(84,1110,71),V(81,1077,98),V(110,1091,77)},
   new[]{.032f,.034f,.017f,.017f},.032f);
  int Strip(string name,int mask,int first,int n,float radius,float bend,int tier=1,int stride=1,float limit=0){
   var path=new Transform[n];
   for(int i=0;i<n;i++)path[i]=B(first+stride*i);
   return c.Strand(name,mask,path,radius*.001f,bend,tier,0,limit);
  }
  var cuffs=new List<int>();var hair=new List<int>();
  int chain=Strip("Pendant",Jewels,377,14,9,1.6f);
  Strip("Pendant",Jewels,402,5,11,18,2);
  foreach(int k in new[]{447,450,452,455,460,463,466,485,489,493,497}){
   int n=k==450?2:k==455?5:k>=485?4:3;
   Strip("Fringe",Fringe,k,n,5,10,k==455?3:1);
  }
  int a=Strip("Braid",Side,469,7,15,34);
  int b=Strip("Braid",Side,476,9,16,34);
  Strip("Hair",Hair,506,7,15,20,2);
  foreach(int i in new[]{520,533,546,559})hair.Add(Strip("Hair",Hair,i,13,31,28));
  for(int j=0;j<4;j++)for(int k=j+1;k<4;k++)
   for(int row=2;row<=12;row++){
    c.Pair(hair[j],row,hair[k],row,.076f);
    if(row>3)c.Pair(hair[j],row,hair[k],row-1,.061f,0,4);
   }
  foreach(int start in new[]{407,427}){
   var ribs=new int[4];
   for(int k=0;k<4;k++){ribs[k]=Strip("Cuff",Cuff,start+k*5,5,11,26);cuffs.Add(ribs[k]);}
   for(int k=0;k<4;k++)for(int row=1;row<=4;row++){
    int other=(k+1)%4;
    float gap=Vector3.Distance(P(start+5*k+row),P(start+5*other+row));
    c.Pair(ribs[k],row,ribs[other],row,gap*.83f,gap*1.14f,2,Cuff,.010f);
    if(k<2)c.Pair(ribs[k],row,ribs[k+2],row,.112f,0,3);
   }
  }
  for(int i=0;i<4;i++)for(int k=4;k<8;k++)for(int j=2;j<=4;j++)
   c.Pair(cuffs[i],j,cuffs[k],j,.029f);
  foreach(int cuff in cuffs)for(int i=2;i<=4;i++){
   for(int j=1;j<14;j+=2)c.Pair(cuff,i,chain,j,.024f);
   for(int j=2;j<7;j++)c.Pair(cuff,i,a,j,.025f);
   for(int j=2;j<9;j++)c.Pair(cuff,i,b,j,.025f);
  }
  foreach(int start in new[]{130,135}){
   int inner=Strip("Ribbon",Bow,start,3,5,18);
   int outer=Strip("Ribbon",Bow,start+3,2,6,18);
   c.Pair(inner,2,outer,1,.014f,0,2);
   foreach(int braid in new[]{a,b}){
    int end=braid==a?6:8;
    c.Pair(inner,2,braid,end,.021f,0,2);
    c.Pair(outer,1,braid,end,.021f,0,2);
   }
  }
  foreach(int start in new[]{175,180}){
   int bow=Strip("Ribbon",Tape,start,5,6,15);
   c.Pair(bow,4,chain,2,.021f,0,2);
  }
  foreach(int start in new[]{501,503})Strip("Ribbon",Tape,start,2,9,12,2);
  Strip("Ribbon",Tape,513,7,10,22,1,1,19);
  foreach(int start in new[]{628,698})Strip("Ribbon",Tape,start,14,9,22,1,1,19);
  foreach(int start in new[]{712,718})Strip("Ribbon",Tape,start,6,9,18,2);
  foreach(int start in new[]{572,642})for(int col=0;col<3;col++)
   Strip("Coat",Coat,start+col,16,16,18,2,3);
  // Independent panels are already posed by the skirt driver. Bound displacement
  // and link non-neighbouring folds rather than treating them as full rigid bodies.
  var panels=new int[16];
  for(int col=0;col<16;col++){
   var path=new Transform[10];
   for(int row=0;row<10;row++)path[row]=B(217+row*16+col);
   panels[col]=c.Strand("Skirt",Hem,path,.006f,36,2,.028f);
  }
  for(int col=0;col<16;col++)for(int row=2;row<10;row++){
   c.Pair(panels[col],row,panels[(col+1)%16],row,.024f,0,3);
   c.Pair(panels[col],row,panels[(col+2)%16],row,.051f,0,4);
   c.Pair(panels[col],row,panels[col],row-2,.026f,0,4);
  }
  return c;
 }
}
}
