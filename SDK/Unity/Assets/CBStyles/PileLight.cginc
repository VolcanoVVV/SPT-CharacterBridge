#ifndef CB_PILE_LIGHT
#define CB_PILE_LIGHT
// Continuous groom normal in world space, shared by the solid core and translucent tips.
// The caller supplies the root tint and fibre density in rest coordinates.
float4 _CBPileLight;
float3 CBPileShade(float3 n, float3 key, float3 view, float lock, float grain,
                   float shell, float contact, float up, float3 root, float3 tip){
 float nl=dot(n,key);
 float fuzz=saturate(_CBPileLight.z);
 float width=max(.022,.6*fwidth(nl));
 float rough=clamp(_CBPileLight.y,0,1.5);
 float ridge=lock*rough;
 float h=.57*nl+.43*up+.17*ridge+.049*grain*rough;
 float diffuse=smoothstep(-.45-width,.77+width,h);
 float dim=saturate(_CBPileLight.x);
 float shade=(1-diffuse)*dim;
 float occ=dim*saturate(contact+.079*max(0,-ridge)*(1.23-diffuse)+.034*(1-shell));
 float edge=1-saturate(abs(dot(n,view)));
 float scatter=edge*edge*(.52+.48*shell)*fuzz;
 float3 c=lerp(tip,root,shade);
 c*=1-occ*float3(.66,.57,.32);
 c+=float3(.044,.051,.070)*scatter*(.31+.69*diffuse);
 c+=(.043*ridge+.062*grain*rough)*(.5+.5*diffuse);
 return max(0,c);
}
#endif
