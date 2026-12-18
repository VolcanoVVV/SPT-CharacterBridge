// Endfield 2.8. Display-referred diffusion approximation, not a second exposure.
// x diffusion, y pigment, z surface sheen, w transmitted / grazing light.
float4 _EF28Skin;
float E28Weight(){
 return saturate(_EF25Tune.x*_EF25Tune.y*1.15)*saturate(_EF27Response.w);
}
float3 E28Skin(EF12Input a,float3 c){
 float face=_EF25Layout.x==1?1:0;
 float3 albedo=a.base;
 // Skin slots may contain neutral adhesive strips and ink. Use the original
 // dye before exposure so warm scene lights cannot turn white details into skin.
 float pigment=smoothstep(.006,.072,albedo.r-albedo.b)*smoothstep(.19,.51,albedo.r);
 float gain=E28Weight()*pigment;
 float3 n=a.n,v=a.view,l=a.light;
 float nv=saturate(abs(dot(n,v))),nl=dot(n,l);
 float nh=saturate(dot(n,E25U(v+l)));
 float edge=1-nv;
 float energy=.32+.68*E25Day();
 float open=1-.70*saturate(a.contact.z);
 float joint=saturate(-1-a.contact.w)*(1-face);
 float thin=(1-smoothstep(.007,.052,a.contact.y))*step(.00001,a.contact.y);
 // Separated channel widths approximate the broad red return around the
 // terminator, without blurring ribbons, stitches or the hair shadow.
 float3 band=smoothstep(float3(-.86,-.70,-.58),float3(.68,.62,.59),nl);
 float3 transmission=band-band.g;
 float roundness=smoothstep(.02,.78,edge);
 float wrap=saturate(.51+.49*nl);
 float shade=1-wrap;
 float3 response=1-(float3(.039,.088,.114)*roundness+float3(.014,.021,.022)*shade);
 response+=transmission*float3(.16,.10,.08);
 float y=E25Y(c);
 float3 base=lerp(c,y.xxx,.36*(1-.39*face));
 base+=float3(-.008,.012,.030)*smoothstep(.42,.82,y);
 base*=1-float3(.001,.012,.019)*joint;
 float3 diffuse=lerp(c,base,_EF28Skin.y);
 float3 t=diffuse*response;
 // Preserve the directional face field. Only the diffuse return is shared.
 t=lerp(t,diffuse,.47*face);
 float depth=1-smoothstep(-.51,.35,nl);
 t+=float3(.036,.032,.031)*depth*open*energy*(1-.68*face);
 t=lerp(diffuse,t,_EF28Skin.x);
 float broad=exp2((nh-1)*12);
 float oil=exp2((nh-1)*51);
 float spec=(broad*.018+oil*.009)*smoothstep(-.1,.6,nl)*open;
 t+=float3(1,.97,.94)*spec*_EF28Skin.z*energy*(1-.48*face);
 // A soft warm return in thin zones and a narrow opposing rim, not an outline.
 float back=smoothstep(-.25,.89,-dot(v,l));
 float scatter=thin*edge*(.10+.9*back)*_EF25Look.z;
 float rim=edge*edge*edge*edge*(.26+.74*smoothstep(-.08,.63,-nl));
 float3 rimLight=float3(.17,.19,.22)*rim*_EFLight.z;
 t+=_EF28Skin.w*open*energy*(rimLight+scatter*float3(.069,.026,.014))*(1-.4*face);
 // Large-scale occlusion beneath overhangs stays legible under studio fill.
 float shelter=smoothstep(.30,.81,1-saturate(a.contact.x));
 t*=1-_EF28Skin.x*(1-.67*face)*shelter*float3(.066,.104,.119);
 return max(0,lerp(c,t,gain));
}
