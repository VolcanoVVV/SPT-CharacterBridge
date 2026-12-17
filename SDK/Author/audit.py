"""只读检查 PMX 映射。扫描后执行，构建后加 --built 检查成品。"""
import argparse
import csv
import json
import re
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def require(ok, message):
    if not ok:
        raise ValueError(message)


def audit(root, built=False, ledger=None):
    config = read(root / 'Mapping.json')
    inspection = read(root / 'Inspection.json')
    role = config['id']
    require(re.fullmatch('[A-Za-z][A-Za-z0-9]{1,29}', role)
            and role.lower() not in ('actions', 'characterbridge'), '角色编号不符合规范')
    require(re.fullmatch('[a-z][a-z0-9.]{2,64}', config.get('namespace', 'local.characterbridge')),
            '命名空间 namespace 格式错误')
    require(config.get('armReach', 0) == 0 and config.get('palmScale', 1) == 1,
            '请保持原比例，设置 armReach=0 和 palmScale=1')
    raw = inspection['bones']
    joints = config['bones']
    keys = set(read(root / 'Author/axes.json')) - {'root'}
    require(len(joints) == 52 and set(joints) == keys, '标准关节名称或数量与 axes.json 不符')
    used = {}
    for name, idx in joints.items():
        if idx is None and name == 'spine_03':
            print('WARN 将插值生成 spine_03，请先核对原模型脊柱。')
            continue
        require(type(idx) is int and 0 <= idx < len(raw), f'关节 {name} 的索引 {idx} 无效')
        require(idx not in used, f'索引 {idx} 已分配给 {used.get(idx)}')
        used[idx] = name
    mats = config['materials']
    require(len(mats) == len(inspection['materials']), '材质数量已变化，请使用新的副本扫描。')
    for i, (entry, src) in enumerate(zip(mats, inspection['materials'])):
        require(entry['index'] == i and entry['name'] == src[0], f'材质槽 {i} 发生变化')
        require(entry['part'] in ('auto', 'head', 'top', 'bottom', 'skip'), f'材质槽 {i} 的分件类型无效')
    for key, morph in config['morphs'].items():
        if morph and morph not in inspection['vertexMorphs']:
            print(f'WARN {key} -> {morph} 不是顶点形变')
    print(f'{role} 原骨骼数={len(raw)} 已映射={len(used)} 材质数={len(mats)}')
    if ledger:
        with ledger.open(encoding='utf-8-sig', newline='') as f:
            rows = list(csv.DictReader(f))
        require(len(rows) == len(raw), '逐骨记录行数不符')
        col='PMX索引' if 'PMX索引' in rows[0] else '索引'
        require({int(r[col]) for r in rows} == set(range(len(raw))), 'Lost or duplicated bone')
        for row in rows:
            i = int(row[col])
            label=raw[i]['name']
            require(row.get('原骨名',row.get('原名')) in (label,"'"+label) and
                    row.get('处理',row.get('类型','')).strip(), f'Check bone {i}')
        print('逐骨记录覆盖完整', len(rows))
    if not built:
        return
    profile = read(root / 'Profiles' / (role + '.json'))
    require(profile['id'] == role, '角色配置编号不符')
    src = root / 'Input' / role
    model = read(src / 'source.json')
    if config.get('performance'):
        from hashlib import sha256
        import gzip
        info=read(root/'Audit/Source.json')
        plan=read(root/'PerformancePlan.json')
        data=read(src/'Performance.json')
        loss=read(root/'Audit/Loss.json')
        digest=sha256(gzip.decompress((root/'Audit/Source.pmx.gz').read_bytes())).hexdigest()
        require(digest==info['sha256']==data['source']==loss['source']==plan['source'],'PMX 原件、审计清单或配方不一致')
        require(len(data['morphs'])==len(info['morphs'])==loss['morphs'],'形变数量不符')
        require(len(data['springs'])==len(profile['secondary'])==loss['simulated'],'物理清单不一致')
        require(len(data['surfaces'])==len(model['materials']),'分材质设置数量不符')
        require(data['vertices']==model['points'],'顶点清单不符')
        require(all(not m['shape'] or m['shape'] in model['shapes'] for m in data['morphs']),'形变映射丢失')
        print('PMX 归档与转换数据通过',digest)
    for p in [src / 'source.bin', *(root / (part + '.meshdata') for part in
                                    ['head', 'top', 'bottom', 'hands'])]:
        require(p.is_file() and p.stat().st_size > 8, f'文件缺失或为空 {p}')
    bones = model['bones']
    for i, bone in enumerate(bones):
        j = i
        chain = set()
        while j != -1:
            require(0 <= j < len(bones) and j not in chain, f'骨骼 {i} 的父级链异常')
            chain.add(j)
            j = bones[j]['parent']
    require(set(profile.get('blinkKeys', [])) <= set(model['shapes']), '缺少眨眼形变')
    if not profile.get('secondary'):
        print('WARN 未配置次级骨骼链，请检查挂件权重和摆动。')
    stage = root / 'ServerStage/SPT_Runtime/user/mods' / ('Volcano-' + role)
    keys = [row['key'] for row in read(stage / 'bundles.json')['manifest']]
    expected = {'characterbridge/' + role.lower() + '.bundle'}
    expected.update(f'volcano_{role.lower()}/{p}.bundle' for p in ['head','top','bottom','hands'])
    require(expected <= set(keys) and len(set(keys)) == len(keys), '资源包键名缺失或重复')
    for key in expected:
        require((stage / 'bundles' / key).stat().st_size > 0, '资源包为空 ' + key)
    print('展示骨骼数', len(bones), '必需资源包数', len(expected))


if __name__ == '__main__':
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('project', type=Path, nargs='?', default=Path.cwd())
    cli.add_argument('--built', action='store_true')
    cli.add_argument('--ledger', type=Path, help='逐骨记录 CSV，应包含 PMX索引、原骨名和处理三列')
    args = cli.parse_args()
    audit(args.project.resolve(), args.built, args.ledger)
    print('AUTHOR AUDIT PASS')

