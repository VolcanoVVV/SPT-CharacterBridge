"""Opt-in PMX paint and secondary motion compiler for CharacterBridge."""
from pathlib import Path
import unicodedata, re, json, collections

# Solver group, Hz, damping ratio, cone in degrees, acceleration response.
PRESETS = {
    'fringe': ('Fringe',5.9,.67,13,.48), 'side': ('Side',4.7,.61,20,.54),
    'hair': ('Hair',4.1,.56,21,.55), 'tuft': ('Hair',5.2,.59,16,.55),
    'silk': ('Ribbon',3.45,.55,16,.52), 'strap': ('Ribbon',4.15,.62,13,.47),
    'tie': ('Ribbon',5.3,.74,10,.42), 'train': ('Ribbon',5.6,.78,8,.36), 'overcoat': ('Coat',4.8,.73,10,.38), 'drape': ('Sleeve',4.8,.73,10,.38), 'metal': ('Metal',5.1,.53,19,.68),
    'coat': ('Coat',4.1,.66,12,.49), 'collar': ('Coat',6.4,.78,6,.25),
    'sleeve': ('Sleeve',3.8,.63,19,.53), 'skirt': ('Skirt',4.5,.65,18,.53),
    'soft': ('Sleeve',4.85,.58,9.5,.52), 'support': ('Sleeve',6.1,.72,5,.36),
    'joint': ('Sleeve',7.2,.79,3,.24)
}
def check(condition, message):
    if not condition: raise ValueError('Zenless: '+message)
def norm(name):
    return unicodedata.normalize('NFKC',name).strip().casefold()
def compile_plan(m,conf,plan,joints):
    cfg=conf['zenless']
    by_name=collections.defaultdict(list)
    for i,b in enumerate(m.B): by_name[norm(b[0])].append(i)
    def resolve(name):
        candidates=by_name[norm(name)]
        check(len(candidates)==1,'missing or ambiguous bone '+name)
        return candidates[0]
    check(set(cfg['skeleton'])==set(conf['bones']) and len(cfg['skeleton'])==52,'expected 52 joints')
    for joint,name in cfg['skeleton'].items():
        check(resolve(name)==conf['bones'][joint],'mapping changed '+joint+' / '+name)
    check(plan['eyes']==[resolve(n) for n in cfg['eyes']] and len(set(plan['eyes']))==2,'eye pair')
    # Direct and descendant weights both count, e.g. eyes with separate glint bones.
    weighted=collections.Counter()
    for g in m.G:
        for i,w in g:
            if w>0: weighted[i]+=1
    descendants=set(weighted)
    for i in weighted:
        visited=set()
        while i>=0:
            check(i not in visited,'cyclic hierarchy')
            visited.add(i)
            descendants.add(i)
            i=m.B[i][2]
    for eye in plan['eyes']:
        check(eye in descendants and m.B[eye][2]==resolve(cfg['skeleton']['head']),'unbound eye')
    for key in ['L_blink_pose','R_blink_pose']:
        morph=m.shapes.get(conf['morphs'][key])
        check(morph and morph[0]==1 and len(morph[1]),'empty blink '+key)
    rules=[(re.compile(pat),style) for pat,style in cfg['motion']]
    overrides={};excluded=[];panels=[];volumes=[]
    for b in m.bodies:
        i=b['bone']
        if not b['mode'] or i<0 or i in conf['bones'].values():continue
        if i not in descendants:
            excluded.append(b['id'])
            continue
        if i in overrides:continue
        name=m.B[i][0]
        style=next((key for pattern,key in rules if pattern.search(name)),None)
        check(style in PRESETS,'classify dynamic bone '+name)
        group,hz,damp,cone,drive=PRESETS[style]
        overrides[i]=dict(body=b['id'],group=group,frequency=hz,damping=damp,degrees=cone,inertia=drive)
    assigned=set()
    for sheet in cfg['panels']:
        rows=len(sheet['chains'][0]);bones=[]
        for chain in sheet['chains']:
            check(rows>=2 and rows==len(chain),'panel dimensions')
            previous=None
            for name in chain:
                i=resolve(name)
                check(i in overrides and i not in assigned,'missing or repeated spring '+name)
                if previous is not None:
                    check(m.B[i][2]==previous,'broken parent chain at '+name)
                assigned.add(i);previous=i
                overrides[i].update(guide=sheet['guide'],follow=sheet['follow'])
                bones.append('pmx_b'+str(i))
        panels.append(dict(bones=bones,rows=rows,travel=sheet['travel'],radius=sheet['radius'],
                           cone=sheet['cone'],minWidth=.80,maxWidth=1.19))
    for a,b,r in cfg['capsules']:
        volumes.append(dict(a=a,b=b,start=joints[a].tolist(),end=joints[b].tolist(),radius=r))
    for name,guide,follow in cfg.get('guides',[]):
        i=resolve(name)
        check(i in overrides and i not in assigned and guide in joints and 0<follow<=1,'invalid guide '+name)
        overrides[i].update(guide=guide,follow=follow)
    # Optional capsules in bind coordinates, driven by weighted auxiliary bones.
    def anchor(name):
        if name in joints:return name
        i=resolve(name)
        check(i not in assigned and i not in conf['bones'].values(),'invalid moving anchor '+name)
        return 'pmx_b'+str(i)
    for v in cfg.get('contactBands',[]):
        a,b=anchor(v['a']),anchor(v['b'])
        check(all(len(v[k])==3 and all(abs(x)<4 for x in v[k]) for k in ('start','end')) and .001<=v['radius']<=.5,'invalid contact band')
        volumes.append(dict(v,a=a,b=b))
    check(len(volumes)<=32,'too many volumes')
    plan.update(overrides=list(overrides.values()),excludeBodies=excluded,panels=panels,volumes=volumes)
    print('KIT ZENLESS',len(overrides),'springs',len(assigned),'contact nodes',len(volumes),'capsules')
def finish(assets,local):
    # Only add missing properties to each private pair, preserving user defaults.
    props="""  [HideInInspector] _CBZenTip ("Nose anchor", Vector) = (0,0,0,0)
  [HideInInspector] _CBZenParams ("Finish, crown, mask, SDF", Vector) = (0,.14,0,0)
  [HideInInspector] _CBZenResponse ("Dye, reflection, spread, rim", Vector) = (1,1,1,1)
  [HideInInspector] _CBZenRig ("Fill, studio, edge, warmth", Vector) = (1,1,1,1)
  [HideInInspector] _CBZenMask ("Spread, gloss, clear coat", 2D) = "white" {}
  [HideInInspector] _CBZenSDF ("Face distance", 2D) = "gray" {}
  [HideInInspector] _CBZenEye ("Eye surface", Float) = 0"""
    for fn in ('Toon.shader','Portrait.shader'):
        shader=local/fn
        text=shader.read_text(encoding='utf-8-sig')
        missing=[row for row in props.splitlines() if row.split()[1] not in text]
        if missing:
            check(text.count(' Properties {')==1,'expected shader properties')
            text=text.replace(' Properties {',' Properties {\n'+'\n'.join(missing))
            shader.write_text(text,encoding='utf8')
    # Share the linear clamp sampler of the display LUT. D3D11 has 16 slots.
    palette=local/'Palette.cginc'
    body=palette.read_text(encoding='utf-8-sig')
    if 'SamplerState sampler_View;' not in body:
        check(body.count('sampler2D _View;')==1 and body.count('tex2Dlod(_View,')==2,
              'merge Palette.cginc and share sampler_View with Zenless 2.0')
        body=body.replace('sampler2D _View;', 'Texture2D _View; SamplerState sampler_View;')
        body=body.replace('tex2Dlod(_View,float4(uv,0,0))','_View.SampleLevel(sampler_View,uv,0)')
        body=body.replace('tex2Dlod(_View,float4(uv+float2(1./33.,0),0,0))','_View.SampleLevel(sampler_View,uv+float2(1./33.,0),0)')
        check('tex2Dlod(_View,' not in body,'custom view LUT in Palette.cginc')
        palette.write_text(body,encoding='utf8')

    # Preserve custom private shaders. Only extend the exact 1.1 eye branch.
    surface=local/'PortraitSurface.cginc'
    body=surface.read_text(encoding='utf-8-sig')
    if 'CBZenFaceContact(' not in body:
        eye='     if(_CBZenEye>.5)occlusion*=lerp(1.,_CBZenEye<1.5?.14:.23,saturate(_CBPlay.y));'
        old=eye+'\n    #endif'
        template=(assets/surface.name).read_text(encoding='utf-8-sig')
        check(body.count(old)==1 and template.count(eye)==1,
              'merge Zenless face contact in Private/PortraitSurface.cginc from the SDK template')
        tail=template.split(eye,1)[1].split('\n',2)[1]
        check('CBZenFaceContact(' in tail,'update Assets/PortraitSurface.cginc before building')
        surface.write_text(body.replace(old,eye+'\n'+tail+'\n    #endif'),encoding='utf8')
    body=surface.read_text(encoding='utf-8-sig')
    if 'CBZenSkinContact(' not in body:
        face='     else if(_CBPlay.x==1)occlusion*=lerp(1.,CBZenFaceContact(i.rest.xyz),saturate(_CBPlay.y));'
        check(body.count(face)==1,'merge Zenless skin contact in Private/PortraitSurface.cginc')
        body=body.replace(face,face+'\n     else if(_CBPlay.x==4)occlusion*=lerp(1.,CBZenSkinContact(n,_CBSelfLight),saturate(_CBPlay.y));')
        surface.write_text(body,encoding='utf8')
    src=(assets/'PmxFinish.cginc').read_text(encoding='utf-8-sig')
    dest=local/'PmxFinish.cginc'
    marker='// Generated by Author/zenless.py'
    if dest.exists():
        before=dest.read_text(encoding='utf-8-sig')
        check(before==src or before.startswith(marker),'custom PmxFinish present, merge it first')
    check('CB_ZENLESS_STYLE' in src,'update Assets/PmxFinish.cginc before building')
    dest.write_text(marker+'\n#define CB_ZENLESS_STYLE 1\n#include "Assets/PmxFinish.cginc"\n',encoding='utf8')

