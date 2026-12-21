// Immutable rest-space sample identity. Clock in seconds, independent of frame rate.
// Re-roll the contour and occupancy only in the dry gap between two contacts.
#ifndef CB_RAIN_EVENTS_V2
#define CB_RAIN_EVENTS_V2

struct RainEvent {
 float age, visibility;
 float4 shape;
};
RainEvent RainSchedule(float seconds,float4 seed,float level){
 RainEvent o;
 float period=3.8+4.9*seed.z+.51*level;
 float cycle=seconds/period+seed.y;
 float n=floor(cycle);
 float4 h=frac(seed.zwxy*float4(13.71,29.36,31.22,17.31)+n*float4(.618034,.414214,.732051,.236068));
 o.age=frac(cycle)*period;
 float end=period*(.79+.18*h.y);
 o.visibility=1-smoothstep(end-.49-.67*h.w,end,o.age);
 o.shape=h;
 return o;
}

struct RainHit {
 #ifdef CB_ACTOR_RAIN
 float contour; // signed distance to the actual contact line, negative inside
 #endif
 RainPrint stamp;
 float mask;
 float front; // instantaneous displaced film, premultiplied by the contact mask
};

float HitUnion(float a,float b,float k){
 float h=saturate(.5+.5*(b-a)/k);
 return lerp(b,a,h)-k*h*(1-h);
}
// t is measured in seconds after first contact. No alpha ramp at birth.
// The sheet redistributes towards the moving edge, then refills. As the
// free edges pull back, the pinned fingers remain, some with an open bay.
// Only the incoming motion is accelerated. The exit, gap and event
// locations stay on the original clock. Never exceed the final footprint.
float RainLandingScale(float t){
 return lerp(.90,1.0,smoothstep(0,.139,t));
}

RainHit RainContactV2(float2 local,float aa,float4 seed,float clearLens,float t,float visible){
 RainHit hit=(RainHit)0;
 float kind=seed.x;
 float angle=(seed.y-.5)*lerp(3.8,.76,clearLens);
 float sn,cs;
 sincos(angle,sn,cs);
 float2 spin=float2(cs,sn);
 float2 lateral=float2(-sn,cs);
 float2 drift=(seed.z-.5)*.19*spin+float2(0,.065);
 float2 v=local/RainLandingScale(t);
 float2 q=float2(dot(v,spin),dot(v,lateral));

 // Radial harmonics of the front. Different sectors touch down and
 // retreat at different times. No polar seam or branch at the origin.
 float2 u=q*rsqrt(max(1e-7,dot(q,q)));
 float2 two=float2(u.x*u.x-u.y*u.y,2*u.x*u.y);
 float2 four=float2(two.x*two.x-two.y*two.y,2*two.x*two.y);
 float lobes=dot(four,float2(u.x,-u.y));
 float sixth=dot(four,float2(two.x,-two.y));
 float ripple=lerp(lobes,sixth,smoothstep(.26,.76,seed.z));
 float tips=saturate(.48+.51*ripple+.31*two.y-.18*u.x+(.45*seed.w-.14)*four.y);
 // Equilibrium footprints. Smooth differences round the ends of the
 // unequal arms. On hair favour elongated attached prints over pools.
 float2 a=q;
 a.x*=1+.18*clearLens-.10*clamp(q.y,-1,1);
 a.x+=.105*(seed.z-.5)*q.y+.052*q.x*q.y;
 float warp=(.05*ripple+.071*two.y+.023*four.x)*(1-.63*clearLens);
 // Fade angular terms at the pole so the notch cannot tear there.
 warp*=smoothstep(.12,.62,dot(q,q));
 float body=length(a)-.96+warp;
 float form=lerp(kind,.69+.30*kind,saturate(clearLens));
 if(form<.225){
  // An open notch advances into the still-connected film from upstream.
  float2 b=a;
  b.x+=.145*(seed.z-.5)+.19*b.y;
  b.y=max(0,b.y+.23-.41*seed.w);
  float bay=length(b)-(.30+.14*seed.z);
  body=-HitUnion(-body,bay,.20);
 }else if(form<.443){
  // Two merging lobes of different dimensions.
  float bulb=length(a-float2(.09,.28))-.712;
  float bud=length(a+float2(.24,.433))-.42-.17*seed.z;
  body=HitUnion(bulb,bud,.25)+warp;
 }else if(form<.657){
  // A side pin holds a crescent open during recoil.
  float bite=length(a-float2(.81,.58*(seed.z-.5)))-.44-.19*seed.w;
  body=-HitUnion(-body,bite,.25);
 }else if(form<.835){
  body=length(a*float2(1.18-.18*clamp(q.y,-1,1),.911))-.985+.45*warp;
 }else{
  body=length(a*float2(1.04,.974))-.966+.28*warp;
 }
  // Already in contact across the print. Only a shallow, broken wave of
  // displaced water crosses the interior. The notch stays open throughout.
  float aTime=t*(.79+.54*seed.w);
  float passTime=smoothstep(0,.193,aTime);
  float pulse=1-smoothstep(.100,.278,aTime);
  // Fade polar terms at the centre to avoid star-shaped pinholes.
  float radial=smoothstep(0,.19,dot(q,q));
  float lane=length(q)+radial*(.092*two.y+.043*ripple+.089*u.x);
  float crest=1-smoothstep(.055,.218+aa,abs(lane-lerp(.16,.97,passTime)));
  float wake=1-smoothstep(.06,.43+aa,abs(lane+.22-.88*passTime));
  float edge=1-smoothstep(-max(.046,aa),max(.046,aa),body);
  float water=1-pulse*(.095+.105*wake+.043*two.x*radial)*(1-crest);
  #ifdef CB_ACTOR_RAIN
  hit.contour=body;
  #endif
  hit.mask=edge*visible*water;
  hit.front=hit.mask*crest*pulse*(.032+.236*tips*tips*radial);
  // A short displacement of the highlight, without scaling the host UVs.
  hit.stamp.uv=v+drift*(.54*pulse*(1-passTime));
  hit.stamp.aa=aa;
  hit.stamp.seed=seed.w;
  return hit;
}

// Size and flow are independently timed. Return the unwrapped phase for
// numerical checks. This is the integral of the speed, not time * speed.
// Each cycle carries at most two brief releases between slow stretches.
float RainDriftPhase(float seconds,float rate,float4 seed){
 float slow=.34+.15*seed.z;
 float cycles=seconds*rate*slow+seed.x;
 float k=floor(cycles);
 float p=frac(cycles);
 float2 h=frac(seed.yw*float2(13.71,17.1)+k*float2(.618034,.414214)+seed.zx);
 float start=.235+.325*h.y;
 float width=.025+.007*seed.x;
 float first=.109*step(.43,h.x);
 float second=.078*step(.90,h.x);
 float release=smoothstep(start-width,start+width,p);
 float follow=smoothstep(start+.135-width,start+.135+width,p);
 return k+p*(1-first-second)+first*release+second*follow;
}
#endif
