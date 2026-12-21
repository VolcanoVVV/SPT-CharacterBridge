// Surface rain, in metres and seconds. No engine uniforms, textures or lighting.
// Inputs are material coordinates, never screen coordinates. See Docs/表面雨水.md.
#ifndef CB_RAIN_SURFACE_MODEL
#define CB_RAIN_SURFACE_MODEL

// x: capillary absorption, y: pinned bead density, z: mobility, w: clear lens (skin/hair).
static const float4 RainCloth   = float4(1,   .07, .09, 0);
static const float4 RainCoating = float4(.08, 1,   .87, 0);
static const float4 RainMetal   = float4(0,   1.12,.94, 0);
static const float4 RainGlass   = float4(0,   .96, .98, .26);
static const float4 RainSkin    = float4(0,   .18, .06, 1);
static const float4 RainHair    = float4(.05, .59, .28, .85);
static const float4 RainSilk    = float4(.30, .54, 1,   .21);

// Coefficients for a dielectric layer over an unchanged substrate.
void RainResponse(float4 t,out float4 bead,out float4 film){
 float scale=1.32-.27*t.x+.17*saturate(t.y)-.35*t.w*(1-smoothstep(.24,.53,t.y));
 bead=float4(t.y,scale,1.12-.53*t.x-.24*t.w,t.z);
 film=float4(1-.34*t.w,.45+1.72*t.x-.39*t.w,.96-.78*t.x-.67*t.w,.84+.96*t.x+.45*t.w);
}
float4 RainSeed(float3 cell){
 float4 p=frac(cell.xyzx*float4(.1031,.1030,.0973,.1099));
 p+=dot(p,p.wzxy+33.33);
 return frac((p.xxyz+p.yzzw)*p.zywx);
}

// Four XY corners for one slice of a continuous 3D value field.
float4 RainCorners(float cell){
 float4 p=frac((cell+float4(0,1,157,158))*.1031);
 p*=p+33.33;
 return frac(p*(p+p));
}
float RainNoise(float3 p){
 float3 i=floor(p), f=frac(p);
 f=f*f*(3-2*f);
 float index=dot(i,float3(1,157,317));
 float4 n=lerp(RainCorners(index),RainCorners(index+317),f.z);
 return lerp(lerp(n.x,n.y,f.x),lerp(n.z,n.w,f.x),f.y);
}
// Fibre staining stays attached to the rest pose. Increasing stored moisture
// moves the boundary outwards instead of scrolling a texture through the cloth.
float RainStain(float3 p,float px,float moisture,float wick,float wake){
 float broad=RainNoise(p*float3(14,7,14));
 float fingers=RainNoise(p*float3(76,7,76)+float3(3,11,7)+1.7*broad);
 float grain=RainNoise(p*float3(286,123,286));
 float field=.42*broad+.47*lerp(fingers,.5,smoothstep(.003,.012,px))
                     +.11*lerp(grain,.5,smoothstep(.0007,.003,px));
 float threshold=.698-.55*moisture;
 float aa=.043+min(.12,px*13);
 float stain=smoothstep(threshold-aa,threshold+aa,field+.19*wake);
 float edge=4*stain*(1-stain);
 float absorbed=moisture*(.27+.24*broad+1.88*stain+.24*edge+.55*wake);
 return saturate(lerp(moisture,absorbed,wick*(1-smoothstep(.012,.04,px))));
}

// Bind-space capillary noise only breaks up the outline. Its origin and
// the centre of each wet patch are independent of the current pose/view.
float RainWick(float3 p,float2 uv,float px,float moisture,float wick,float sites,float wake){
 #ifdef CB_RAIN_V2
 // Use the actual sheet samples for the wet cores. The fibre pattern
 // and threshold are material data, not functions of pixel footprint.
 // A moving highlight or stream must not displace existing wet boundaries.
 float root=RainNoise(p*float3(15,8,15));
 float3 lane=p+float3(.008,-.014,.006)*(root-.5);
 float fibre=RainNoise(lane*float3(112,5.7,112));
 // Fine diffusion follows the same UV interpolation as the print on the cloth.
 // Keep site ownership in the bind chart, including mirrored/overlapping islands.
 float grain=RainNoise(float3(uv*131,2.7+fibre));
 float field=.37*sites+.26*root+.26*fibre+.11*grain;
 float margin=field-(.596-.35*moisture);
 float wet=smoothstep(-.061,.057,margin);
 float bloom=smoothstep(-.19,.075,margin);
 float amount=.26+.13*root+.39*bloom+1.36*wet;
 // Attenuate contrast at distance only after evaluating the footprint.
 // Runoff can darken a narrow trail, never rewrite the threshold.
 float absorption=lerp(1,amount,1-smoothstep(.006,.024,px));
 // A stream may glint on absorbent cloth, but its moving tail must
 // not repaint the cloth's underlying wet area on every frame.
 return saturate(moisture*lerp(1,absorption,wick));
#else
 float broad=RainNoise(p*float3(19,9,19));
 float fingers=RainNoise(p*float3(92,6,92)+.97*broad);
 float grain=RainNoise(p*float3(279,151,279));
 float field=.29*sites+.25*broad+.36*lerp(fingers,.5,smoothstep(.003,.012,px))
             +.10*lerp(grain,.5,smoothstep(.0007,.003,px));
 float aa=.052+min(.105,px*10);
 float centre=.606-.36*moisture;
 float stain=smoothstep(centre-aa,centre+aa,field+.19*wake);
 float absorbed=moisture*(.32+.26*broad+1.59*stain+.65*stain*(1-stain)+.55*wake);
 return saturate(lerp(moisture,absorbed,wick*(1-smoothstep(.012,.04,px))));
 #endif
}

// Normalised bead coordinates in the cell's orthogonal frame. Pin the upper
// end, round the lower end. The Jacobian also bends the specular normal.
float RainCap(float3 q,float3 down,float seed,float clearLens,out float3 gradient){
 float y=dot(q,down);
 float3 side=q-y*down;
 float stretch=lerp(.08,.39,clearLens)*(.4+.6*seed);
 float a=1+stretch+.11*(1-y);
 float3 shape=side*a+down*y;
 float d=dot(shape,shape);
 gradient=side*(a*a)+down*(y-.11*a*dot(side,side));
 return sqrt(d);
}

// Downhill in the same material frame as the cell seed. Near a horizontal
// pole use a fixed tangent for a legible print. Runoff is gated by slope.
// The caller supplies a unit bind normal and a unit rest-space flow axis.
float3 RainBindDown(float3 face,float3 axis){
 float3 tangent=axis-face*dot(face,axis);
 if(dot(tangent,tangent)<1e-6){
  float3 fallback=abs(face.x)<.8 ? float3(1,0,0) : float3(0,0,1);
  tangent=fallback-face*dot(face,fallback);
 }
 return tangent*rsqrt(max(1e-20,dot(tangent,tangent)));
}

struct RainDrop {
 float3 slope;
 float coverage,height,edge,imprint;
 float3 offset;   // Dimensionless centre offset in the unrotated rest frame.
 float radius,seed;
};
// One band of 3D droplets intersected by the surface. Store the seed in band.w,
// nominal radius in millimetres in band.x and probability in band.y.
RainDrop RainPinned(float3 p,float3 down,float px,float4 band,float pitch,
                    float size,float density,float variation,float warpAmount,float clearLens){
 RainDrop o=(RainDrop)0;
 float radius=band.x*.001*size;
 float fade=1-smoothstep(.55,1.65,px/max(radius,1e-6));
 if(fade<=0 || band.y<=0 || density<=0)return o;
 float3 axis=normalize(float3(.37+band.w*.013,.78,1));
 float3 grid=(p-2*axis*dot(axis,p))/pitch+band.w*float3(2.31,1.71,3.93);
 float4 h=RainSeed(floor(grid));
 float rnd=frac(h.x*17.31+h.z*13.47);
 float r=min(.415,radius/pitch*lerp(1,.52+1.02*rnd*rnd,variation));
 float3 warp=1+warpAmount*(h.zxy-.5)*.28;
 float3 q=(frac(grid)-.5-(h.xyz-.5)*max(0,.96-2*r/warp))/max(.0001,r);
 float3 gradient;
 float dist=RainCap(q*warp,down-2*axis*dot(axis,down),h.y,clearLens,gradient);
 gradient*=warp;
 float aa=clamp(.5*px/max(1e-6,pitch*r),.025,.78);
 float occupancy=smoothstep(h.w*.96,h.w*.96+.04,saturate(density*band.y));
 float z=sqrt(saturate(1-dist*dist));
 o.coverage=(1-smoothstep(1-aa,1+aa,dist))*occupancy*fade;
 // Flat wet print with a feathered contact boundary. Keep the older cap
 // outputs available to hosts that model raised drops.
 float feather=max(aa*1.10,.055);
 o.imprint=(1-smoothstep(1-feather,1+feather,dist))*occupancy*fade;
 o.slope=(gradient-2*axis*dot(axis,gradient))*(.90/max(.53,z));
 float3 local=q*warp;
 o.offset=local-2*axis*dot(axis,local);
 o.radius=r*pitch;
 o.seed=h.z;
 o.height=z*r*pitch;
 o.edge=smoothstep(.64,1,dist);
 return o;
}

// Input and output are linear RGB. Only a change of tint and a bounded
// sheen on the substrate are needed. No lens, rim, normal offset or depth.
float3 RainFlat(float3 filmColor,float3 reflection,float mask,float trail,float clearFilm,float shine){
 float tint=lerp(.27,.15,clearFilm)+.065*trail;
 float3 sheen=min(reflection,.028)*(.17+.13*trail)*shine;
 return filmColor*(1-mask*tint)+mask*sheen;
}

// Evaluate a 2D print in the tangent section of the 3D cell. Intersecting
// near the cell pole must shorten the highlight along with the visible print.
struct RainPrint {
 float2 uv;       // downhill is +y, centre 0, visible radius approx. 1
 float aa;
 float seed;
};
#ifdef CB_RAIN_V2
 #include "RainEventsV2.hlsl"
#endif
RainPrint RainSection(RainDrop d,float3 down,float3 face,float px){
 RainPrint s;
 float z=dot(d.offset,face);
 float span=sqrt(max(.04,1-z*z));
 s.uv=float2(dot(d.offset,cross(face,down)),dot(d.offset,down))/span;
 s.aa=clamp(.55*px/max(.00001,d.radius*span),.035,.8);
 s.seed=d.seed;
 return s;
}

// Roll off just the added light near white. Do not clip the host's HDR colour.
float3 RainAddLight(float3 base,float3 addition){
 float3 room=saturate(1-base);
 float3 shoulder=max(.0001,room*.42);
 float3 extra=max(0,addition-room*.58);
 return base+min(room*.58,addition)+min(room*.42,extra*shoulder/(extra+shoulder));
}

// Short reflection of an extended source and a transmitted lower lobe.
// The base colour remains unshifted. There is no specular normal or ring.
float3 RainClearPrint(float3 base,RainPrint s,float clearFilm,float keyX,float illumination,float shine){
 float hair=saturate((1-clearFilm)*6.67);
 float2 q=s.uv;
 q.x*=lerp(1.34,1.13,saturate(q.y+.45));
 float aperture=frac(s.seed*13.9);
 float x=q.x+(.5-s.seed)*.48-.27*keyX;
 float width=.108+.28*aperture;
 float a=s.aa;
 float r=length(q);
 float lineY=q.y+.52+.62*x*x+.19*x*keyX+.12*(s.seed-.5);
 float band=1-smoothstep(.076-1.36*a,.076+1.36*a,abs(lineY));
 band*=1-smoothstep(width-a*1.4,width+a*1.4,abs(x));
 float crisp=1-smoothstep(.09,.36,a);
 float arc=band*crisp*smoothstep(.20,.94,aperture)*lerp(.14,1,smoothstep(.36,.9,frac(s.seed*5.3)));
 float lower=smoothstep(-.38,1,q.y)*(1-smoothstep(.58,1.12,abs(q.x)));
 float edge=smoothstep(.825-a,.97+.6*a,r)*smoothstep(-.78,.30,q.y);
 #ifdef CB_RAIN_V2
 float3 tint=base*(1-.32*edge);
 #else
 float3 tint=base*(1-.53*edge);
 #endif
 float scatter=(.001+.081*lower*lower)*(1-edge);
 float strength=lerp(.33,1,hair)*illumination*shine;
 #ifdef CB_RAIN_V2
 // A small sky reflection spans a few pixels on a moving dark lock.
 // Widen the filtered band and conserve energy as the footprint shrinks.
 float span=.14+.22*aperture;
 float feather=max(.035,a);
 float strip=(1-smoothstep(.06-feather,.10+feather,abs(lineY)))*
             (1-smoothstep(span-feather,span+feather,abs(x)));
 float glint=strip*saturate(.105/feather)*lerp(.08,.72,smoothstep(.15,.85,aperture));
 arc=max(arc,glint*hair);
 scatter+=hair*(.004+.084*lower*lower)*(1-edge);
 #endif
 float sparkle=arc*(.61+.81*smoothstep(.64,.91,aperture))*(1.93-1.43*smoothstep(.03,.27,abs(x)));
 return RainAddLight(tint,strength*float3(.79,.936,1)*(scatter+sparkle));
}

// Fractured reflection on textured finishes. All variation is evaluated in
// rest space. Remove the two noise octaves before they become subpixel.
float3 RainBrokenPrint(float3 base,float3 reflection,float3 p,float px,RainPrint s,
                       float keyX,float illumination,float shine,float trail,float hard){
 float coarse=RainNoise(p*966+float3(5,31,61));
 float fine=RainNoise(p*2838);
 coarse=lerp(coarse,.5,smoothstep(.00047,.00142,px));
 fine=lerp(fine,.5,smoothstep(.00019,.00061,px));
 float grain=(coarse-.5)*.74+(fine-.5)*1.36;
 float2 q=s.uv;
 float bands=abs(dot(q,float2(.72,.41))+.18*keyX-.35+grain*.65);
 float bounce=saturate(.52+.56*q.y+.84*grain-.52*bands);
 float facets=smoothstep(.17,.55,grain+.225*bounce);
 float breakup=saturate((1.0-length(q))*.96+grain+.35);
 float3 sky=lerp(float3(.33,.54,.76),float3(.87,.83,.63),smoothstep(.33,.69,.66*coarse+.34*(1-fine)+.23*(s.seed-.5)));
 float amount=lerp(.48,1,smoothstep(.06,.71,s.seed))*(1-smoothstep(.14,.50,s.aa));
 float3 gloss=sky*(.083*bounce+.182*facets+.198*facets*facets*facets*facets)+min(reflection,.24)*(.46+bounce);
 #ifdef CB_RAIN_V2
 // Short reflected ribbons, coherent within a print. Grain only fractures
 // their edges. Keep the surface visible through the middle of the film.
 float2 axis=float2(.86,.32+.27*s.seed);
 float ribbon=dot(q,axis)+.32*keyX+.21*grain-.23;
 float stripe=1-smoothstep(.048,.19+s.aa,abs(ribbon));
 float broken=smoothstep(.08,.64,coarse+.32*fine-.13*abs(q.y));
 float window=stripe*broken*(1-smoothstep(.42,.95,abs(q.y+.12)));
 float3 reflectedSky=lerp(float3(.36,.59,.79),float3(.92,.81,.61),smoothstep(.22,.87,s.seed+.25*grain));
 float facet=smoothstep(.18,.46,grain+.21*bounce);
 float3 flake=lerp(reflectedSky,sky,.48);
 gloss=flake*(.10*bounce+.16*facet+.12*facet*facet+.45*window)+min(reflection,.34)*(.51+.66*bounce);
 #endif
 float3 streak=min(reflection*1.9,.5)*(.88+.38*grain);
 streak+=float3(.029,.036,.042)*saturate(.72+.84*grain);
 return RainAddLight(base*(1-hard*(.21+.21*breakup+.14*grain)),hard*shine*illumination*lerp(gloss*amount,streak,trail));
}

// Substrate response before individual prints. Input colours are linear.
// facing = N.H, nv = N.V. Both cosines and the shadow factor are in [0,1].
float3 RainFinishColor(float3 base,float3 wetColor,float4 traits,float liquid,float soak,
                       float tint,float specular,float facing,float nv,float shadow){
 // Rain darkens the hair between streaks. Retain the original pigmentation
 // on light strands. Smooth, dark coatings catch a broad reflected sky.
 float lightness=dot(base,float3(.2126,.7152,.0722));
 float damp=saturate(min(liquid*2.15,soak*6));
 float dark=1-smoothstep(.065,.41,lightness);
 float hair=smoothstep(.42,.79,traits.w)*smoothstep(.21,.51,traits.y);
 wetColor*=1-damp*hair*saturate(tint*6.5)*lerp(float3(.19,.15,.11),float3(.636,.501,.425),dark);
 float gloss=saturate((1-traits.x)*1.15)*(1-smoothstep(.19,.74,traits.w));
 float window=.25*smoothstep(.52,1,facing)+.75*smoothstep(.63,.98,nv);
 float sheen=damp*gloss*dark*(.18+1.19*window)*(1-shadow)*lerp(.42,1,smoothstep(.001,.012,lightness));
 wetColor+=sheen*(float3(.012,.020,.026)+base*1.07)*saturate(specular*5);
 return wetColor;
}

// A protected textile can wick water and carry a highlight simultaneously.
// Keep a connected strip on runoff, and use a softer, less granular print
// when the underlying material admits water.
float3 RainTextilePrint(float3 wet,RainPrint s,float trail,float keyX,float light,float shine){
 float2 q=s.uv+float2(-.21*keyX,.38);
 float a=max(.05,s.aa);
 float arc=1-smoothstep(.19-a,.29+a,length(q*float2(.76,1.24)));
 float clarity=(1-smoothstep(.16,.55,a))*smoothstep(.25,.78,s.seed);
 float3 sky=float3(.70,.86,1);
 #ifdef CB_RAIN_V2
 clarity=lerp(.36,1,smoothstep(.18,.72,s.seed))*(1-smoothstep(.22,.64,a));
 #endif
 return RainAddLight(wet*(.61-.12*trail),sky*light*shine*(.012+.23*arc*clarity+.085*trail));
}

static const float RainPitch=.202;
struct RainRun {
 float trail,head,wake,radius;
 float3 slope;
 RainPrint leading;
};
// A travelling leading bead, a narrower receding ribbon and the wider absorbed halo.
// Both distance along the downhill tangent and the side distance are in metres.
RainRun RainRunoff(float3 p,float3 down,float3 face,float px,float seconds,
                   float amount,float size){
 RainRun o=(RainRun)0;
 float4 seed=RainSeed(floor(p/RainPitch)+57);
 float3 q=frac(p/RainPitch)-.5;
 float3 delta=(q-(seed.xyz-.5)*float3(.67,.22,.67))*RainPitch;
 float3 side=cross(face,down);
 float y=dot(delta,down),x=dot(delta,side);
 float border=max(abs(q.x),max(abs(q.y),abs(q.z)));
 float gate=(1-smoothstep(.406,.499,border))*(1-smoothstep(.055,.107,abs(dot(delta,face))));
 gate*=smoothstep(.79*seed.w,.79*seed.w+.21,saturate(amount));
 #ifdef CB_RAIN_V2
 float phase=frac(RainDriftPhase(seconds,.058+.052*seed.y,seed));
 #else
 float phase=frac(seconds*(.058+.052*seed.y)+seed.x);
 #endif
 float front=.166*(smoothstep(.09,.86,phase)-.5);
 float age=front-y;
 float life=smoothstep(0,.13,phase)*(1-smoothstep(.73,1,phase));
 float radius=clamp(size*(.0021+.0018*seed.x),.00045,.006);
 float bend=.0034*sin(78*y+seed.z*43)+.0013*sin(191*y+seed.y*27)+.00045*sin(410*y);
 x+=bend;
 float tail=smoothstep(-.002,.003,age)*(1-smoothstep(.073,.185,age));
 float width=radius*(.80+.12*sin(y*243)+.095*sin(y*552))*(1-.67*saturate(age*6));
 float aa=max(.00008,.58*px);
 float2 cap=float2(x,age*.68)/radius;
 float r=length(cap);
 float blur=clamp(aa/radius,.025,.88);
 o.leading.uv=float2(cap.x,-cap.y);
 o.leading.aa=blur;
 o.leading.seed=seed.z;
 o.head=gate*life*(1-smoothstep(1-blur,1+blur,r));
 o.trail=gate*life*tail*(1-smoothstep(max(0,width-aa),width+aa,abs(x)));
 o.wake=gate*life*tail*(1-smoothstep(width,4*width+aa,abs(x)));
 o.slope=lerp(side*.40*clamp(x/width,-1,1),side*cap.x-down*cap.y*.68,o.head);
 o.radius=lerp(.36*width,radius*sqrt(saturate(1-r*r)),o.head);
 return o;
}
#endif
