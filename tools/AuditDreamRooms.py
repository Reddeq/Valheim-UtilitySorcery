"""Audit installed RoomLists and SoftReferences without instantiating vanilla scripts.
Requires UnityPy (supply its module directory with --python-path if needed).
Only metadata is written; meshes, materials and other game assets are never exported.
"""
import argparse
import collections
import hashlib
import json
import re
import sys
from pathlib import Path


def audit(install):
    import UnityPy
    base = install / 'valheim_Data/StreamingAssets/SoftRef'
    manifests = [(base / name).read_text() for name in ('manifest_extended', 'manifest')]
    entries = {}
    for manifest in manifests:
        entries.update({a: (b, p) for a, b, p in re.findall(r'- asset ID: (\w+)\s+bundle: (\w+)\s+path in bundle: ([^\r\n]+)', manifest)})
    list_bundles = {b for b, p in entries.values() if '/RoomLists/' in p and p.endswith('.prefab')}
    dependencies = set()
    for bundle in list_bundles:
        for manifest in manifests:
            match = re.search(r'^- bundle: ' + re.escape(bundle) + r'\n  dependencies: *\n(.*?)(?=^- bundle:|^assets:|\Z)', manifest, re.M | re.S)
            if match:
                dependencies.update(re.findall(r'^  - (\w+)', match[1], re.M))
    scripts = {}
    # Discover MonoScripts through the RoomList dependencies rather than pinning a
    # bundle hash to one game release. Small shared script bundles are inspected first.
    for dependency in sorted(dependencies, key=lambda b: (base / 'Bundles' / b).stat().st_size):
        env = UnityPy.load(str(base / 'Bundles' / dependency))
        scripts.update({o.path_id: o.read().m_ClassName for o in env.objects if o.type.name == 'MonoScript'})
        if {'Room', 'RoomConnection', 'RandomSpawn'}.issubset(set(scripts.values())):
            break
    if not {'Room', 'RoomConnection', 'RandomSpawn'}.issubset(set(scripts.values())):
        raise ValueError('Cannot resolve required MonoScripts from RoomList dependencies')
    listed = {}
    for bundle in sorted({b for b, p in entries.values() if '/RoomLists/' in p and p.endswith('.prefab')}):
        print('RoomList bundle:',bundle,flush=True)
        env = UnityPy.load(str(base / 'Bundles' / bundle))
        for key, pointer in env.container.items():
            if '/roomlists/' not in key.lower():
                continue
            for c in pointer.read().m_Component:
                if c.component.type.name != 'MonoBehaviour':
                    continue
                for room in c.component.read_typetree().get('m_rooms', []):
                    if not room['m_theme'] & (2 | 8):
                        continue
                    v = room['m_prefab']['m_assetID']
                    aid = ''.join('%08x' % v['v' + str(i)] for i in (3, 2, 1, 0))
                    listed.setdefault(aid, []).append(dict(list=key, enabled=room['m_enabled'], theme=room['m_theme']))
    # Also inspect unregistered prefabs whose paths suggest these themes. Classification
    # below always uses the actual Room component, never the path as a theme decision.
    candidates = set(listed) | {a for a, (_, p) in entries.items() if '/Rooms/' in p and p.endswith('.prefab') and ('forestcrypt' in p.lower() or 'sunkencrypt' in p.lower())}
    rooms = []
    other_themes = []
    print('Candidate room prefabs:',len(candidates),flush=True)
    for aid in sorted(candidates):
        bundle, asset_path = entries[aid]
        env = UnityPy.load(str(base / 'Bundles' / bundle))
        pointer = next(p for k, p in env.container.items() if k.lower() == asset_path.lower())
        nodes = []
        ports = []
        flags = None

        def walk(go, prefix, position, rotation, scale, active):
            nonlocal flags
            components = [c.component for c in go.read().m_Component]
            tr = next(c.read_typetree() for c in components if c.type.name == 'Transform')
            name = go.read().m_Name
            node_path = prefix + '/' + name if prefix else name
            def vec(v): return [v[k] for k in ('x', 'y', 'z')]
            def rotate(q, v):
                x, y, z, w = q
                uv = [y*v[2]-z*v[1], z*v[0]-x*v[2], x*v[1]-y*v[0]]
                uuv = [y*uv[2]-z*uv[1], z*uv[0]-x*uv[2], x*uv[1]-y*uv[0]]
                return [v[i]+2*(w*uv[i]+uuv[i]) for i in range(3)]
            def mul(a, b):
                x,y,z,w=a; X,Y,Z,W=b
                return [w*X+x*W+y*Z-z*Y, w*Y-x*Z+y*W+z*X, w*Z+x*Y-y*X+z*W, w*W-x*X-y*Y-z*Z]
            local = vec(tr['m_LocalPosition']); rot = [tr['m_LocalRotation'][k] for k in ('x','y','z','w')]; scl = vec(tr['m_LocalScale'])
            if prefix:
                offset = rotate(rotation, [local[i]*scale[i] for i in range(3)])
                position = [position[i]+offset[i] for i in range(3)]
                rotation = mul(rotation,rot); scale = [scale[i]*scl[i] for i in range(3)]
            active = active and bool(go.read().m_IsActive)
            node = dict(path=node_path, transformID=next(c.path_id for c in components if c.type.name == 'Transform'), parentTransformID=tr['m_Father']['m_PathID'], active=active, localPosition=local, localRotation=rot, localScale=scl, position=position, components=[])
            for c in components:
                kind = c.type.name
                if kind == 'Transform': continue
                d = c.read_typetree()
                if kind == 'MonoBehaviour':
                    kind = scripts.get(d['m_Script']['m_PathID'], 'UnknownMonoBehaviour')
                    if kind == 'Room':
                        flags = {k: v for k,v in d.items() if k not in ('m_GameObject','m_Script','m_Name','m_musicPrefab')}
                    if kind == 'RoomConnection':
                        forward = rotate(rotation,[0,0,1]); outward=[-v for v in forward]
                        direction = min(range(4),key=lambda i:sum((outward[k]-[[0,0,1],[1,0,0],[0,0,-1],[-1,0,0]][i][k])**2 for k in range(3)))
                        ports.append(dict(name=name,point=dict(zip(('x','y','z'),position)),outward=direction,forward=forward,type=d['m_type'],entrance=d['m_entrance'],allowDoor=d['m_allowDoor']))
                fields = {k:v for k,v in d.items() if k in ('m_chanceToSpawn','m_notInLava','m_OffObject','m_dungeonRequireTheme','m_requireBiome','m_minElevation','m_maxElevation','m_IsTrigger','m_Enabled','m_Size','m_Center','m_Radius','m_Height','m_Convex','m_Intensity','m_Range','m_Type','m_LODs','m_LocalAABB','m_Mesh')}
                node['components'].append(dict(type=kind,**fields))
            nodes.append(node)
            transform = next(c.read() for c in components if c.type.name == 'Transform')
            for child in transform.m_Children:
                walk(child.read().m_GameObject, node_path, position, rotation, scale, active)
        walk(pointer,'',[0,0,0],[0,0,0,1],[1,1,1],True)
        if flags is None or not flags['m_theme'] & (2|8):
            other_themes.append(dict(id=Path(asset_path).stem,assetID=aid,flags=flags,registration=listed.get(aid,[])))
            continue
        counts = dict(collections.Counter(c['type'] for n in nodes for c in n['components']))
        rooms.append(dict(id=Path(asset_path).stem,assetID=aid,bundle=bundle,path=asset_path,registration=listed.get(aid,[]),flags=flags,ports=sorted(ports,key=lambda p:p['name']),counts=counts,nodes=nodes))
        print(rooms[-1]['id'], flags['m_theme'], flags['m_size'], 'ports',len(ports),'flags',{k:v for k,v in flags.items() if v and k not in ('m_theme','m_size','m_enabled','m_Enabled','m_weight')},flush=True)
    return dict(assemblySHA256=hashlib.sha256((install/'valheim_Data/Managed/assembly_valheim.dll').read_bytes()).hexdigest(),manifestSHA256=hashlib.sha256((base/'manifest').read_bytes()).hexdigest(),softRefHash=(base/'hash').read_text().strip(),otherThemes=other_themes,rooms=sorted(rooms,key=lambda r:(r['flags']['m_theme'],r['id'])))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('install',type=Path)
    parser.add_argument('output',type=Path)
    parser.add_argument('--python-path')
    args=parser.parse_args()
    if args.python_path:sys.path.insert(0,args.python_path)
    args.output.write_text(json.dumps(audit(args.install),ensure_ascii=False,indent=2)+'\n',encoding='utf8')
