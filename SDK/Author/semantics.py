"""PMX authoring semantics. Index original data without renaming or rescaling it."""
import math
import re
import unicodedata

# Order matters. Prefer authored names, then known translations. Never infer by substring.
MORPHS = {
    'jaw_open_pose': ('あ', 'あ２', 'mouthA', 'jawOpen', 'A', '张嘴'),
    'mouth_i': ('い', 'mouthI', 'I', '咿'),
    'mouth_u': ('う', 'mouthU', 'phoneme_oo_pose', 'U', '呜'),
    'mouth_e': ('え', 'mouthE', 'E', '诶'),
    'mouth_o': ('お', 'mouthO', 'O', '哦'),
    'L_blink_pose': ('ウィンク', 'blinkLeft', 'eyeBlinkLeft', '左眨眼', 'まばたき', 'blink', '眨眼'),
    'R_blink_pose': ('ウィンク右', 'blinkRight', 'eyeBlinkRight', '右眨眼', 'まばたき', 'blink', '眨眼'),
    'smile_pose': ('口角上げ', 'にっこり', 'mouthSmile', 'smile', '嘴角上扬'),
    'frown_pose': ('口角下げ', 'mouthFrown', 'frown', '嘴角下压'),
    'brow_up_pose': ('上', 'browUp', '抬眉'),
    'brow_down_pose': ('下', 'browDown', '压眉'),
    'lip_corner_wide_pose': ('口横広げ', 'mouthWide'),
    'lip_corner_narrow_pose': ('口横狭め', 'mouthNarrow'),
    'wide_pose': ('びっくり', 'surprise', '睁大双眼'),
    'smile': ('笑い',),  # Legacy eye expression kept distinct from the lip corners.
}


def token(name):
    name = unicodedata.normalize('NFKC', name).casefold().strip()
    return re.sub(r'[\s_.-]', '', name.removeprefix('mixamorig:'))


class Index:
    def __init__(self, rows, conflicts):
        self.names = {}
        self.conflicts = conflicts
        for index, labels in rows:
            for label in labels:
                if label:
                    self.names.setdefault(token(label), set()).add(index)

    def find(self, key, *labels):
        for label in labels:
            matches = self.names.get(token(label))
            if matches:
                if len(matches) == 1:
                    return next(iter(matches))
                self.conflicts[key] = sorted(matches)
                return None


def skeleton(rows, standard=lambda name: '', info=None):
    conflicts, parents, mapped = {}, {}, {}
    raw = Index(((i, (b[0],)) for i, b in enumerate(rows)), conflicts)
    fallback = Index(((i, (standard(b[0]), info[i]["en"] if info else "")) for i, b in enumerate(rows)), conflicts)

    def add(key, parent, *labels):
        parents[key] = parent
        mapped[key] = raw.find(key, key, *labels)
        if mapped[key] is None and key not in conflicts:
            mapped[key] = fallback.find(key, *labels)

    add('pelvis', 'root', '下半身', '腰', 'Hips')
    add('spine_01', 'pelvis', '上半身', 'Spine')
    add('spine_03', 'spine_01', '上半身1', 'Chest', 'Spine1')
    add('spine_05', 'spine_03', '上半身2', 'UpperChest', 'Spine2')
    # Some PMX chains are numbered 1 -> 3 -> 2. Trust a direct intermediate
    # spine node over a translated Chest alias that repeats the upper joint.
    lower, mid, upper = (mapped[k] for k in ('spine_01', 'spine_03', 'spine_05'))
    if lower is not None and upper is not None and 'spine_03' not in conflicts:
        between = rows[upper][2]
        if mid == upper:
            mapped['spine_03'] = None
        if mid in (None, upper) and 0 <= between < len(rows) and rows[between][2] == lower:
            if token(rows[between][0]) in ('上半身3', 'chest', 'spine1', 'spine03'):
                mapped['spine_03'] = between
    add('neck_01', 'spine_05', '首', 'Neck')
    add('head', 'neck_01', '頭')
    eyes = []
    for side, jp, en in [('l', '左', 'Left'), ('r', '右', 'Right')]:
        eye = 'eye_' + side
        labels = (eye, jp+'目', jp+'眼', en+'Eye')
        found = raw.find(eye, *labels)
        if found is None and eye not in conflicts:
            found = fallback.find(eye, *labels)
        eyes.append(-1 if found is None else found)
        for parent, chain in [
            ('spine_05', [('clavicle', '肩', 'Shoulder'), ('upperarm', '腕', 'UpperArm Arm'),
                          ('lowerarm', '肘 ひじ', 'LowerArm ForeArm'), ('hand', '手首', 'Hand')]),
            ('pelvis', [('thigh', '足D 足', 'UpperLeg UpLeg'), ('calf', 'ひざD 膝D 膝 ひざ', 'LowerLeg Leg'),
                        ('foot', '足首D 足首', 'Foot'), ('ball', '足先EX つま先EX つま先', 'Toes ToeBase')])
        ]:
            for part, japanese, english in chain:
                key = part+'_'+side
                add(key, parent, *[jp+t for t in japanese.split()], *[en+t for t in english.split()])
                parent = key
        for finger, label in [('thumb','親'), ('index','人'), ('middle','中'), ('ring','薬'), ('pinky','小')]:
            parent = 'hand_'+side
            base = 'Little' if finger == 'pinky' else finger.title()
            for n, joint in enumerate(('Proximal','Intermediate','Distal'), 1):
                key = f'{finger}_0{n}_{side}'
                num = n-1 if finger == 'thumb' and token(jp+'親指0') in raw.names else n
                add(key, parent, jp+label+'指'+str(num), jp+label+'差指'+str(num),
                    en+base+joint, en+'Hand'+finger.title()+str(n))
                parent = key
    return parents, mapped, eyes, conflicts


def expressions(morphs, conflicts):
    source = Index(((r['id'], (r['name'], r['en'])) for r in morphs if r['type']==1), conflicts)
    result = {}
    for key, labels in MORPHS.items():
        idx = source.find(key, key, *labels)
        if idx is not None:
            name = morphs[idx]['name']
            ids = [r['id'] for r in morphs if r['name']==name]
            if len(ids)>1:
                conflicts[key] = ids
                idx = None
        result[key] = morphs[idx]['name'] if idx is not None else ''
    return result


def inspect(conf, rows, morphs, count):
    errors, owners = [], {}
    for key, i in conf['bones'].items():
        if key == 'spine_03' and i is None:
            continue
        if type(i) is not int or not 0 <= i < len(rows):
            errors.append('未映射或越界 '+key)
        elif i in owners:
            errors.append('关节重复 '+key+' / '+owners[i])
        else:
            owners[i] = key
    for key, name in conf['morphs'].items():
        if not name:
            continue
        matches = [r for r in morphs if r['name']==name]
        if len(matches)!=1 or matches[0]['type']!=1:
            errors.append('表情来源缺失、重名或不是顶点形变 '+key+' / '+name)
            continue
        data = matches[0]['rows']
        if any(not 0 <= i < count or not all(map(math.isfinite, xyz)) for i,*xyz in data):
            errors.append('表情数据越界或非有限值 '+key)
        elif not any(x or y or z for _,x,y,z in data):
            errors.append('表情没有顶点位移 '+key)
    return errors
