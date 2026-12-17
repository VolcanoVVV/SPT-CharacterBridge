bl_info = {
    "name": "CharacterBridge · UEAnim 导入",
    "author": "CharacterBridge Tools",
    "version": (1, 1, 0),
    "blender": (5, 0, 0),
    "location": "3D 视图 > N > CharacterBridge",
    "category": "Import-Export",
    "description": "UEFormat v10 动作预览、动态表情恢复与 CharacterBridge 轨道导出",
}
import bpy
from bpy.props import BoolProperty, EnumProperty, FloatProperty, IntProperty, StringProperty, PointerProperty
from .core import convert


class CBUE_Settings(bpy.types.PropertyGroup):
    source: StringProperty(name="动画",subtype='FILE_PATH')
    output: StringProperty(name="输出目录",subtype='DIR_PATH',default="//CB-Motion")
    clip: StringProperty(name="轨道名",description="留空沿用 UEAnim 内部名称")
    title: StringProperty(name="显示名称",description="动作仓库的显示名称")
    ident: IntProperty(name="动作编号",min=0,max=254,default=0,description="0 为自动分配，保留 1、2")
    fps: FloatProperty(name="帧率",min=0,max=240,default=0,description="0 为自动识别")
    loop: EnumProperty(name="循环",items=[('AUTO','自动识别','名称中包含独立 Loop 字段时闭合'),
        ('LOOP','循环闭合','末帧复制首帧'),('ONCE','保留结尾','保留全部原始姿势')])
    phase: IntProperty(name="起始偏移（帧）",default=0,description="循环段的身体和表情同步偏移")
    in_place: BoolProperty(name="原地模式",description="仅忽略水平位移，保留下蹲和跳跃的高度变化")
    replace: BoolProperty(name="允许覆盖同名轨道",description="只更新同名动作，保留已有音频绑定")
    keep: BoolProperty(name="在独立场景中预览",default=True)
    profile: StringProperty(name="角色配置",subtype='FILE_PATH',description="指定目标角色的骨骼配置 JSON")


class CBUE_OT_Convert(bpy.types.Operator):
    bl_idname = 'cbue.convert'
    bl_label = '导入并生成 .motion'
    bl_description = '导出骨骼、表情、目录和检查报告'

    def execute(self, context):
        cfg=context.window_manager.cbue
        if not cfg.source or not cfg.output:
            self.report({'ERROR'},'请选择输入文件和输出目录')
            return {'CANCELLED'}
        if not bpy.data.is_saved and cfg.output.startswith('//'):
            self.report({'ERROR'},'未保存的工程请使用绝对输出路径')
            return {'CANCELLED'}
        try:
            args={k:getattr(cfg,k) for k in ('clip','title','ident','fps','replace','in_place','keep','loop','phase')}
            if cfg.loop=='ONCE':args['phase']=0
            result=convert(bpy.path.abspath(cfg.source),bpy.path.abspath(cfg.output),
                           profile=bpy.path.abspath(cfg.profile) if cfg.profile else '',**args)
        except Exception as exc:
            self.report({'ERROR'},str(exc))
            return {'CANCELLED'}
        s=f"#{result['id']}  {result['clip']}  ·  {result['duration']:.3f} 秒"
        context.window_manager.cbue_result='\n'.join([s,
            f"骨骼 {result['bones']}   表情 {result['matched']}   动态 {result['dynamic']}",
            *result['warnings']])
        self.report({'WARNING'} if result['warnings'] else {'INFO'},s)
        return {'FINISHED'}


class CBUE_PT_Main(bpy.types.Panel):
    bl_label='UEAnim 动作导入'
    bl_idname='CBUE_PT_main'
    bl_space_type='VIEW_3D'
    bl_region_type='UI'
    bl_category='CharacterBridge'

    def draw(self,context):
        ui=self.layout
        cfg=context.window_manager.cbue
        ui.label(text='目标角色 · 选中的 UEFormat 骨架',icon='ARMATURE_DATA')
        for k in ('source','output','clip','title'):
            ui.prop(cfg,k)
        ui.label(text="轨道名留空沿用原名，编号与帧率填 0 自动识别")
        row=ui.row(align=True)
        row.prop(cfg,'ident')
        row.prop(cfg,'fps')
        ui.prop(cfg,'loop')
        if cfg.loop!='ONCE':
            ui.prop(cfg,'phase')
        ui.prop(cfg,'profile')
        ui.label(text='请选择目标角色的配置文件')
        for k in ('in_place','keep','replace'):
            ui.prop(cfg,k)
        row=ui.row()
        row.scale_y=1.5
        row.operator('cbue.convert',icon='IMPORT')
        if context.window_manager.cbue_result:
            box=ui.box()
            for line in context.window_manager.cbue_result.splitlines():
                box.label(text=line)
            if cfg.output:
                box.operator('wm.path_open',text='打开输出目录',icon='FILE_FOLDER').filepath=bpy.path.abspath(cfg.output)


classes=(CBUE_Settings,CBUE_OT_Convert,CBUE_PT_Main)


def register():
    for cls in classes:
        bpy.utils.register_class(cls)
    bpy.types.WindowManager.cbue=PointerProperty(type=CBUE_Settings)
    bpy.types.WindowManager.cbue_result=StringProperty()


def unregister():
    del bpy.types.WindowManager.cbue_result
    del bpy.types.WindowManager.cbue
    for cls in reversed(classes):
        bpy.utils.unregister_class(cls)

