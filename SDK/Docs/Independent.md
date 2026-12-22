# 独立服务端与角色语音 V1

适用于 SPT 4.1.6、客户端和 SDK 0.8.68.34、CharacterBridge.Server 2.0.0。旧版说明中依赖 WTT、为每个角色生成 DLL 或使用 LegacyServer 参数的步骤只适用于旧版。

## 角色怎么装

服务端只装一份 CharacterBridge.Server。每个角色对应一个数据目录。以鉴定师为例，目录如下。

```text
SPT_Runtime/user/mods/CharacterBridge.Server/
  CharacterBridge.Server.dll
  Roles/
    Appraiser/
      CharacterBridge.Server.json
      bundles.json
      db/CustomHeads/appraiser.json
      db/CustomClothing/appraiser.json
      bundles/characterbridge/appraiser.bundle
      bundles/volcano_appraiser/  (head、top、hands、bottom)
      Voices.json                (可选)
      bundles/voices/            (可选)
```

- SDK 内的 ServerTemplates/Appraiser/Volcano-Appraiser 是制作目录名。导出后用 Roles/Appraiser。原有角色数据、资源路径、外观 ID 与作者说明保留，旧版角色注册 DLL 不进入 Roles。
- 角色模型、动作、可选语音通过 SPT 的资源清单分发。角色包按 ID 附带需要的客户端扩展，解压到游戏根目录后位于 BepInEx/plugins/CharacterBridgeRoles/<ID>/。普通角色没有 DLL。框架仍需要 SPT 及相应的客户端插件和共享资源。
- 关服后再增减角色。旧的 user/mods/Volcano-Appraiser 和新目录同时存在时，新服务端将跳过该角色，检查启动日志中的 CB701。不要直接合并两份不同版本。其他依赖 WTT 的模组仍需自己的前置。
- 如需卸载带语音的角色，先在工坊切换回原生声音并换上仍会保留的外观。自定义声音的 ID 写入 PMC 存档，删除资源前应让存档解除引用。切换脚本只回退模组文件，不会还原游玩进度。

## 工坊操作

在主菜单用 Ctrl+F11 打开工坊，进入切换角色和装备的列表。右上角“切换语音”可切到声音列表。选择“使用语音”，确认显示“当前语音”。选择其他角色会保留当前声音。重新创建角色实例后生效，可在下一局验证。战局内、Scav 或仓库有待保存试穿时不允许提交。

角色按稳定的角色 ID 选择。服务端从当前会话取 PMC 并核对档案 ID 和阵营，一次写入头、上装、手套和下装。声音通过同一接口单独保存。只列出当前阵营可用且无版本限制的默认声音，包括符合条件的第三方声音。现有表演音乐、舞蹈、口型和其他模组的语音逻辑保持原样。

## 作者如何加声音

1. 在完成初次角色构建后，进入 ServerTemplates/<角色ID>/Volcano-<角色ID>/。创建 UTF-8 编码的 Voices.json。下例仅供演示，请换成自己稳定、唯一的 24 位小写十六进制 ID。禁止与已有角色记录、其他声音或游戏 ID 冲突。
2. 提供匹配当前 EFT 的 Unity Voice 资源包和 TagBank 数据。内部名采用 cbv_角色小写名_变体，示例为 cbv_appraiser_jp。将可由游戏加载的 Voice 主资源放在 bundles/voices/cbv_appraiser_jp_voice.bundle。若音频独立打包，另放 bundles/voices/cbv_appraiser_jp_audio.bundle，主包需按该依赖构建。单包形式可将 separateAudio 设为 false 并省略音频分包。裸 WAV、MP3 或重命名文件无法替代 Voice 资源。
3. 运行 Kit.ps1 -Step Repack -Role Appraiser。导出器按清单生成资源键和依赖。无需手动修改模板中的 bundles.json。检查 Build/Appraiser-Server.zip，再将角色目录安装到同版本框架，重启服务端与客户端。
4. 一包可含 1 到 16 个语音变体。key 以小写字母开头，限小写字母与数字，共 1 到 20 位。label 是工坊显示名，最长 48 字符。换语言可新增一条记录，请为每个变体独立分配 ID 与资源。角色没有附加声音时省略 Voices.json 和相关资源。

```json
{
  "version": 1,
  "voices": [
    {
      "id": "a43f0f3721fc8031799b23da",
      "key": "jp",
      "label": "鉴定师 · 日语",
      "separateAudio": true
    }
  ]
}
```

## 联调与发布

- Kit.ps1 -Step Client 同时编译客户端与服务端。客户端安装包输出到 `Build/Packages` 下的独立目录，选装[舞蹈](Dance.md)请加 `-WithDance`。TestRegistration.ps1 在隔离副本中测试新入口。
- POST /characterbridge/v1/workshop 使用 SPT 会话。请求字段为 Action、Profile 和 Value。list 返回 current 与 voices。outfit 的 Value 是角色 ID。voice 的 Value 是声音 ID。只有返回 OK 时客户端才确认保存。PROFILE、REJECT 或 FAILED 时请刷新并核对安装、档案和资源。
- 语音包的结构检查覆盖清单、键名、路径、依赖和 ID。运行时仍需验证具体 Voice 资源的 TagBank、不同语句、阵营和游戏版本。多人环境要确保相关客户端装有同版本框架并取得同一套资源。本轮没有对 Fika 做联机验收。
