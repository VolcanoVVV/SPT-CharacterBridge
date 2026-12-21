// Native precipitation, as distinct from the longer-lived accumulated wetness.
// The game classifies intensity <= .01 as no rain. Manual rain and local
// water contact remain independent. Preserve the SDK without an active sky.
float _RainIntensity;
float CBActiveRain(float stored){
 #ifdef CB_RAIN_V2
 // The same weather sample that drove absorption wins over the camera global.
 // Older clients leave W at zero. Contact and the editor keep their own input.
 if(_CBPlanes.w>=1)return stored*smoothstep(1.01,1.028,_CBPlanes.w);
 #endif
 if(!CBHasSky())return stored;
 return stored*smoothstep(.01,.028,_RainIntensity);
}
