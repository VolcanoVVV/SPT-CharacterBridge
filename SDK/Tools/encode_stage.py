"""Blender 5.3. Encode only the rendered images from the SDK validation pass."""
from pathlib import Path
import bpy
base=Path(__file__).resolve().parents[1]/'Build'/'Performance'
paths=[base/'Frames'/('%03d.png'%i) for i in range(180)]
if not all(p.is_file() for p in paths):raise ValueError('请先启用 CB_PMX_REEL=1 执行回读验证')
scene=bpy.context.scene
edit=scene.sequence_editor_create()
clip=edit.strips.new_image('角色回读',str(paths[0]),channel=1,frame_start=1)
for p in paths[1:]:clip.elements.append(p.name)
scene.frame_start=1;scene.frame_end=len(paths)
scene.view_settings.view_transform='Standard'
r=scene.render
r.resolution_percentage=100
r.resolution_x=640;r.resolution_y=832
r.fps=24;r.fps_base=1
r.image_settings.media_type='VIDEO'
r.image_settings.file_format='FFMPEG'
r.ffmpeg.format='MPEG4'
r.ffmpeg.codec='H264';r.ffmpeg.audio_codec='NONE'
r.ffmpeg.constant_rate_factor='HIGH'
r.filepath=str(base/'Preview.mp4')
r.use_sequencer=True
bpy.ops.render.render(animation=True)
