using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Only display text is translated. Property paths and serialized enum values remain stable.
internal static class CBLabels {
 static readonly Dictionary<string,string> labels=new Dictionary<string,string>();
 static CBLabels(){
  foreach(var pair in @"artInk 分区描边
invertFaceField 反相脸影灰度
faceShadow2 二代脸部阴影
nte3 异环 3.0
faceContrast 脸影对比度
faceSoftness 脸影柔和度
ef25 终末地 2.5
ef26 终末地 2.6
ef26Light 2.6 光照
ef27 终末地 2.7
ef27Response 2.7 材质响应
ef28 终末地 2.8
ef28Skin 2.8 皮肤
ef30 终末地 3.0
ef30Light 3.0 光照
ef30Material 3.0 材质
ef31 终末地 3.1
ef31Detail 3.1 细节
ef40 终末地 4.0
ef40Mix 4.0 混合
ef41 终末地 4.1
ef41Mix 4.1 混合
ef42 终末地 4.2
ef42Mix 4.2 混合
ef43 终末地 4.3
ef50 终末地 5.0
ef50Highlight 5.0 高光图
ef50Layer 5.0 材质层
ef50Mask 5.0 遮罩图
ef50Mix 5.0 混合
ef50Sdf 5.0 面部距离场
ef50Split 5.0 分区
efBangs 刘海
efCast 投影
efChart 颜色图表
efColor 材质颜色
efControls 材质控制
efFinish 表面处理
efLegacyRain 旧版雨效
efNose 鼻部
efProjected 投射
efSilk 丝绸
efSkip 跳过处理
endfield 终末地
endfieldRegion 终末地区域
generation 着色代际
inkOverride 覆盖描边
inkTint 描边颜色
inkZone 描边分区
lightModule 光照模块
rainModule 雨效模块
sceneLight 场景光照
separateSclera 独立眼白
technique 渲染方式
wave25 鸣潮 2.5
waveAnchor 面部锚点
waveBangs 刘海
waveControl 控制图
waveDay 日间
waveDetail 细节
waveExclude 排除区域
waveFace 面部
waveLut 颜色查找表
waveNight 夜间
waveNose 鼻部
waveRamp 明暗色带
waveShadow 阴影
waveSoftness 柔边
action 动作
actionId 动作编号
ambient 环境动作
audio 音频
baseFabricSlot 基础面料槽
blink 眨眼
eyeDepth 眼部深度
eyeFibers 虹膜纤维
eyeGloss 眼部光泽
eyeOptics 眼部光学
finishType 表面类型
glossMask 光泽遮罩
hosiery 丝袜材质
hosieryMask 丝袜遮罩
hybrid 混合模式
latex 乳胶
layerMask 分层遮罩
longStreaks 长条水痕
preset 预设
rainMask 雨效遮罩
rig 骨架
runoff 水流
schema 数据格式
size 大小
slot 材质槽
speed 速度
stockings 丝袜
surfaceID 表面编号
surfaceMix 表面混合
surfaces 表面材质
useSourceRig 使用原始骨架
wet 潮湿程度
waterZones 水效区域
selectors 分件匹配名称
firstPerson 第一人称分件
scale 整体比例
rootLift 骨盆高度修正
ik 逆向运动学权重
studioGain 预览亮度
joints 关节映射
chains 四肢骨骼链
palms 手掌校准
secondary 次级骨骼
source 展示骨名称
driver 游戏驱动骨
start 起始关节
mid 中间关节
end 末端关节
tipLift 末端抬升量
wrist 手腕
forward 前方参考
left 左侧参考
right 右侧参考
fingers 手指
frequency 频率
damping 阻尼
inertia 惯性
maxDegrees 最大角度
group 分组
radius 半径
radiusMM 半径（毫米）
density 密度
specular 高光
seed 随机种子
bone 骨骼
bones 骨骼列表
parent 父节点
root 根节点
offset 偏移
limitMM 位移上限（毫米）
response 响应强度
weightBones 指定权重骨
weightPrefix 权重骨名前缀
shape 形态键
minY 高度下限
maxY 高度上限
stiffness 刚度
gravity 重力
coordinates 坐标模式
ankle 踝部中心
knee 膝部中心
thigh 大腿中心
heights 踝膝腿高度
circumference 周长
tintedUnderlay 使用底色修正
underlay 底色
heelToeMask 脚跟和脚尖遮罩
topBandMask 袜口遮罩
maskUV 遮罩缩放与偏移
hosieryType 织物厚度
surface 表面质感
knit 编织方式
garment 款式
functional 功能与面料
denier 纤度（D）
baseColor 底色
opacity 不透明度
skinTransmission 肤色透出量
fabricDensity 织物密度
roughness 粗糙度
smoothness 光滑度
specularIntensity 高光强度
sheenIntensity 丝光强度
highlightWidth 高光宽度
microNormalStrength 微表面法线
fiberScale 纤维频率
fiberDensity 纤维密度
fiberDirection 纤维方向
knitNormalStrength 编织法线强度
knitScale 编织频率
meshHoleSize 网孔尺寸
meshYarnWidth 网线宽度
laceMask 蕾丝遮罩
ribScale 罗纹频率
pattern 印花
patternMask 印花遮罩
patternColor 印花颜色
patternScale 印花比例
patternContrast 印花对比度
patternUV 印花缩放与偏移
backSeam 后缝线
cubanHeel 加深脚跟
reinforcedToe 加固袜头
convertibleOpen 打开脚底开口
seamWidth 缝线宽度
bandWidth 袜口宽度
stretchAmount 拉伸量
wetness 湿润度
wetnessResponse 湿润响应
dropletDensity 水珠密度
dropletSize 水珠尺寸
wetSpecular 湿润高光
flowSpeed 流动速度
atlas 材质分区图
orm 遮蔽粗糙金属图（ORM）
detail 细节法线
tiling 平铺次数
detailStrength 细节强度
regions 分区列表
name 名称
metal 金属度
coat 清漆
pearl 珠光
mix 混合比例
anisotropy 各向异性
grain 颗粒感
wear 磨损量
rain 雨水类型
beads 凝珠
flow 流动
film 水膜
values 表面参数
edge 边缘强度
ink 内线权重
band 明暗过渡
contour 织物边缘透光
fiberPower 纤维反射指数
sheen 织物光泽
wetDark 湿润暗化
wetSpec 湿润高光
wetRim 湿润边光
glint 高光集中度
filmSpec 涂层高光
silk 丝绸反射
threadDetail 织纹细节
tension 拉伸透色
impactDrops 雨滴冲击
dropNormal 水珠法线
dropSeconds 水珠寿命（秒）
sideCoverage 侧面覆盖
enabledForBuild 构建时启用
role 角色编号
style 渲染风格
slots 材质槽
folder 贴图目录
part 部位
layout 贴图通道排列
color 底色
shade 暗部
normal 法线
packed 通道贴图
emission 自发光
ramp 明暗色带
positiveY 法线正向
normalScale 法线强度
lineOffset 几何线宽增减
lineMap 线宽图
note 提示
light 明暗分布
finish 高光与边缘
chroma 色彩响应
shadow 阴影颜色".Split('\n')){
   int at=pair.IndexOf(' ');labels[pair.Substring(0,at)]=pair.Substring(at+1).Trim();
  }
 }
 internal static string Local(string key,string fallback){
  if(string.IsNullOrEmpty(key))return fallback;
  switch(key){
   case "Multiply contour RGB and width px":return "轮廓颜色与像素宽度";
   case "Fringe eye window X Y Z radius":return "刘海透眼中心与半径";
   case "Sheer UV bounds":return "薄纱纹理坐标范围";
   case "Hosiery contrast":return "丝袜对比度";
   case "Preview gain":return "预览亮度";
  }
  if(labels.TryGetValue(key,out var name))return name;
  return System.Text.RegularExpressions.Regex.IsMatch(key,@"[\u3400-\u9fff]")?key:fallback+"（"+key+"）";
 }
 internal static string Name(string key)=>Local(key,"自定义字段");
 internal static void Draw(SerializedProperty p,string label=null,bool children=true){
  var title=new GUIContent(label??Name(p.name),p.propertyPath+"  "+p.tooltip);
  if(!children||p.propertyType!=SerializedPropertyType.Generic||!p.hasVisibleChildren){
   EditorGUILayout.PropertyField(p,title,children);return;
  }
  p.isExpanded=EditorGUILayout.Foldout(p.isExpanded,title,true);
  if(!p.isExpanded)return;
  using(new EditorGUI.IndentLevelScope()){
   if(p.isArray){
    int count=EditorGUILayout.DelayedIntField("数量",p.arraySize);
    if(count!=p.arraySize)p.arraySize=Mathf.Max(0,count);
    for(int i=0;i<p.arraySize;i++)Draw(p.GetArrayElementAtIndex(i),"第 "+(i+1)+" 项");
    return;
   }
   var it=p.Copy();var end=p.GetEndProperty();
   for(bool enter=true;it.NextVisible(enter)&&!SerializedProperty.EqualContents(end,it);enter=false)Draw(it.Copy());
  }
 }
 internal static void DrawAll(SerializedObject so){
  so.Update();var p=so.GetIterator();
  for(bool enter=true;p.NextVisible(enter);enter=false)if(p.name!="m_Script")Draw(p.Copy());
  so.ApplyModifiedProperties();
 }
}
[CustomEditor(typeof(ToonSurfacePreset))]
public sealed class CBSurfaceInspector:Editor {
 public override void OnInspectorGUI()=>CBLabels.DrawAll(serializedObject);
}
[CustomEditor(typeof(CBStyleProfile))]
public sealed class CBProfileInspector:Editor {
 public override void OnInspectorGUI(){
  EditorGUILayout.HelpBox("建议从角色配方进入材质工作室编辑。这里直接修改保存的风格，悬停可查看原始字段名。",MessageType.Info);
  CBLabels.DrawAll(serializedObject);
 }
}
