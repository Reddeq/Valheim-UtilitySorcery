"""Validate an installed-game metadata audit against current and historical catalogs.
Writes static projection estimates, not Unity runtime measurements.
"""
import argparse
import collections
import json
import re
from pathlib import Path


def compare(audit_path, catalog_path, historical_path, source_path, output):
    audit = json.loads(audit_path.read_text(encoding='utf8'))
    catalog = json.loads(catalog_path.read_text(encoding='utf8'))
    historical = json.loads(historical_path.read_text(encoding='utf8'))
    source = source_path.read_text(encoding='utf8')
    content = set(re.findall(r'"(\w+)"', source.split('Content = new HashSet<string>', 1)[1].split('};', 1)[0]))
    native = {r['id']: r for r in audit['rooms']}
    definitions = catalog['rooms'] + catalog['endcaps']
    assert len({d['id'] for d in definitions}) == len(definitions)
    for d in definitions:
        r = native[d['prefab']]
        assert d['size'] == r['flags']['m_size'], d['id']
        assert (d['kind'] == 'EndCap') == bool(r['flags']['m_endCap']), d['id']
        assert r['flags']['m_theme'] & (2 if d['theme'] == 'SunkenCrypt' else 8), d['id']
        assert len(d['ports']) == len(r['ports']), d['id']
        assert d['rotations'] == [0, 1, 2, 3], d['id']
        for port, actual in zip(d['ports'], r['ports']):
            assert sum((port['point'][k] - actual['point'][k]) ** 2 for k in ('x', 'y', 'z')) < .02 ** 2, d['id']
            assert port['outward'] == actual['outward'] and port['type'] == actual['type'], d['id']
            assert port['width'] == 2 and port['height'] == 3, d['id']
    current = {d['id']: d for d in definitions}
    for d in historical['rooms'] + historical['endcaps']:
        assert all(current[d['id']][k] == v for k, v in d.items()), d['id']

    def retained(room, restored):
        included = set()
        for index, node in enumerate(room['nodes']):
            if index and (not node['active'] or node['parentTransformID'] not in included):
                continue
            kinds = {c['type'] for c in node['components']}
            forbidden = content - {'RandomSpawn'} if restored else content
            if kinds & forbidden or restored and kinds & {'Rigidbody', 'EffectArea'}:
                continue
            if restored and 'RandomSpawn' in kinds:
                spawn = next(c for c in node['components'] if c['type'] == 'RandomSpawn')
                if spawn['m_OffObject']['m_PathID'] or any(spawn.get(k) for k in ('m_dungeonRequireTheme', 'm_requireBiome', 'm_notInLava')):
                    continue
                if spawn['m_minElevation'] > -10000 or spawn['m_maxElevation'] < 10000:
                    continue
                chance = spawn['m_chanceToSpawn']
                if chance < 100:
                    family = re.sub(r' \(\d+\)$', '', node['path'].rsplit('/', 1)[-1])
                    if family not in {'CastleKit_groundtorch', 'CastleKit_groundtorch_green', 'waterflow'}:
                        continue
                    h = 2166136261
                    for char in node['path']:
                        h = ((h ^ ord(char)) * 16777619) & 0xffffffff
                    if not chance > 0 or h % 10000 >= chance * 100:
                        continue
            included.add(node['transformID'])
        return [n for n in room['nodes'] if n['transformID'] in included]

    def stats(nodes):
        counts = collections.Counter(c['type'] for n in nodes for c in n['components']
                                     if c.get('m_Enabled', True) and not c.get('m_IsTrigger', False))
        return dict(objects=len(nodes), meshes=counts['MeshRenderer'],
                    colliders=sum(v for k, v in counts.items() if k.endswith('Collider')), lights=counts['Light'])

    rows = []
    old_ids = {d['id'] for d in historical['rooms'] + historical['endcaps']}
    for d in definitions:
        r = native[d['prefab']]
        assert 'UnknownMonoBehaviour' not in r['counts'], d['id']
        old = retained(r, False)
        new = retained(r, True)
        paths = {n['path'] for n in new}
        for n in new:
            assert not {c['type'] for c in n['components']} & (content - {'RandomSpawn'}), n['path']
        if d['id'] == 'sunkencrypt_new_Room1':
            podium = d['id'] + '/Room/podium'
            assert podium not in {n['path'] for n in old} and podium in paths
            assert sum(any(c['type'] == 'BoxCollider' for c in n['components']) for n in new if n['path'].startswith(podium)) >= 2
            assert not any('/LOOT/TreasureChest' in p for p in paths)
        rows.append(dict(id=d['id'],theme=d['theme'],historical=d['id'] in old_ids,before=stats(old),after=stats(new),
                         restored=[n['path'] for n in new if n['path'] not in {p['path'] for p in old}]))
    result = dict(note='Offline estimates from serialized active branches; not instantiated Unity component counts or physics timings.', rooms=rows)
    output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf8')
    print('Validated', len(native), 'native rooms;', len(definitions), 'catalog sources; unchanged historical definitions:', len(old_ids))
    for key in ('before', 'after'):
        print('Historical 8 templates', key, {k:sum(r[key][k] for r in rows if r['historical']) for k in ('objects','meshes','colliders','lights')})
    print('All', len(definitions), 'catalog', catalog['version'], 'templates:', {k:sum(r['after'][k] for r in rows) for k in ('objects','meshes','colliders','lights')})


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('audit', type=Path)
    p.add_argument('output', type=Path)
    p.add_argument('--catalog',type=Path,default=Path('assets/dreams/rooms.json'))
    p.add_argument('--historical',type=Path,default=Path('assets/dreams/rooms-v1.json'))
    p.add_argument('--source',type=Path,default=Path('src/Dreams/DreamRoomCatalog.cs'))
    a=p.parse_args()
    compare(a.audit,a.catalog,a.historical,a.source,a.output)
