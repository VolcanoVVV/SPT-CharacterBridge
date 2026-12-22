// 自定义环境响应。输入与输出依次为雾化、远景、角色积雪量，均为零到一。
// normal 为世界空间法线。region 依次为面部与眼部、头发、金属、皮肤。
// 可直接读取 _CBEnvSky1、_CBEnvLand1、_CBEnvAir1 等环境信号。
// 示例：response.z *= lerp(1.0, 0.6, saturate(region.y));
float3 CBWeatherStyle(float3 response,float3 normal,float4 region){
 return response;
}
