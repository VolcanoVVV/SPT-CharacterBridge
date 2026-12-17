# 0.8.28 制作工具验证报告

验证环境为 Windows、PowerShell 7、Blender 5.3、Unity 2022.3.43f1 D3D11、.NET 10、SPT 4.1.6 及 WTT-ServerCommonLib 3.0.8。

两次构建均从独立目录导出。Nova01 同时编译了可选 Fika 扩展。Mira02 以私有渲染器重打包并验证 F12 参数定义。仅保留统计数字，未附带原始角色资产、个人配置及测试服务器。

## Nova01

~~~text
KIT reach l 0.1026
KIT reach r 0.1033
KIT PART head 30488 34077
KIT PART top 36862 41404
KIT PART bottom 8858 10337
KIT PART hands 14195 17454
PF head tris=34077 bones=58 restError=3.488272E-07 moved=29821 mats=10
PF top tris=41404 bones=58 restError=3.637837E-07 moved=8580 mats=4
PF bottom tris=10337 bones=58 restError=1.715657E-07 moved=4020 mats=1
PF hands tris=17454 bones=40 restError=3.637837E-07 moved=8051 mats=3
PF BUNDLES PASS
PF mesh vertices=75897 triangles=85818 bones=53 shapes=4 maxWeights=4
PF CORE shared shader bundle, characters=1
PF SERVER Volcano-Nova01 key=characterbridge/nova01.bundle entries=5
KIT renderer=CharacterBridge/Portrait tracks=1
KIT joints=52 portrait diff=71236 endpoint=0.009227438
KIT VALIDATION PASS Nova01
[Volcano.Nova01] Customizations 6/6, Ragman offers 2/2.
~~~

## Mira02

~~~text
KIT reach l 0.12
KIT reach r 0.12
KIT PART head 20026 25374
KIT PART top 16910 26723
KIT PART bottom 4273 6906
KIT PART hands 6036 9618
PF head tris=25374 bones=58 restError=2.440603E-07 moved=19601 mats=21
PF top tris=26723 bones=58 restError=3.637837E-07 moved=3269 mats=17
PF bottom tris=6906 bones=58 restError=1.691889E-07 moved=1541 mats=7
PF hands tris=9618 bones=40 restError=3.637837E-07 moved=3018 mats=6
PF BUNDLES PASS
PF mesh vertices=40964 triangles=59003 bones=53 shapes=4 maxWeights=4
PF CORE shared shader bundle, characters=1
PF SERVER Volcano-Mira02 key=characterbridge/mira02.bundle entries=5
KIT renderer=CharacterBridge/Role/Mira02/Portrait tracks=1
KIT joints=52 portrait diff=63777 endpoint=0.0281083
KIT VALIDATION PASS Mira02
[Volcano.Mira02] Customizations 6/6, Ragman offers 2/2.
~~~

## 未覆盖

实际游戏内穿戴、登录、正式联机、动态布料调优和全部动作均需针对目标角色另行验收。历史样例和工具不是首轮构建依赖。