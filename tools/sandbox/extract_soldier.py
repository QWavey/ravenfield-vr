"""The game's own soldier for the sandbox's body view, read from Ravenfield's files (the game is not started): the "Soldier" skinned
mesh of the player's actor prefab ("Player Fps Actor/Actor Parent/Soldier Ragdoll/Soldier"), skinned in the pose its bones are
stored in, with the team uniforms "Actor Blue" and "Actor Red" (textures "blue" and "red"), and where its bones are.

    python tools/sandbox/extract_soldier.py            writes reports/sandbox/data/soldier/

Needs UnityPy (pip install UnityPy). The files are the game's: they stay in reports/ (not in the repository), as the weapon
exports do. The sandbox's space is the export's: Unity's made right-handed (z negated), metres, the soldier's feet at the
origin, facing -Z."""
import json
import os
import sys

import numpy as np

STEAM_GAME = r'C:\Program Files (x86)\Steam\steamapps\common\Ravenfield\ravenfield_Data'
MESH_RENDERER_NAME = 'Soldier'
PREFAB = 'Player Fps Actor'


def quat_mat(q):
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def local_matrix(t):
    m = np.eye(4)
    p, q, s = t.m_LocalPosition, t.m_LocalRotation, t.m_LocalScale
    m[:3, :3] = quat_mat((q.x, q.y, q.z, q.w)) @ np.diag([s.x, s.y, s.z])
    m[:3, 3] = (p.x, p.y, p.z)
    return m


def world_matrix(t):
    """The transform's matrix in its prefab root's space (the root itself counts as the identity)."""
    chain = []
    while t is not None:
        chain.append(t)
        t = t.m_Father.read() if t.m_Father.path_id else None
    m = np.eye(4)
    for tr in reversed(chain[:-1]):  # (from under the root down)
        m = m @ local_matrix(tr)
    return m


def path_of(t):
    names = []
    while t is not None:
        names.append(t.m_GameObject.read().m_Name)
        t = t.m_Father.read() if t.m_Father.path_id else None
    return '/'.join(reversed(names))


def main():
    import UnityPy
    from UnityPy.helpers.MeshHelper import MeshHandler
    game = sys.argv[1] if len(sys.argv) > 1 else STEAM_GAME
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.join(here, '..', '..', 'reports', 'sandbox', 'data', 'soldier')
    os.makedirs(out, exist_ok=True)
    env = UnityPy.load(os.path.join(game, 'resources.assets'))
    smr = None
    for o in env.objects:
        if o.type.name != 'SkinnedMeshRenderer':
            continue
        r = o.read()
        try:
            mesh_name = r.m_Mesh.read().m_Name
            go = r.m_GameObject.read()
            p = path_of(go.m_Transform.read())
        except Exception:
            continue
        if mesh_name == MESH_RENDERER_NAME and p.startswith(PREFAB + '/') and p.endswith('/' + MESH_RENDERER_NAME):
            smr = r
            break
    if smr is None:
        sys.exit('The soldier mesh was not found in resources.assets.')
    mesh = smr.m_Mesh.read()
    h = MeshHandler(mesh)
    h.process()
    verts = np.array(h.m_Vertices, np.float64).reshape(-1, 3)
    normals = np.array(h.m_Normals, np.float64).reshape(-1, 3)
    uvs = np.array(h.m_UV0, np.float64).reshape(-1, 2)
    # (Per vertex: the handler's bone weights and indices, four each.)
    w_arr = np.array(h.m_BoneWeights, np.float64).reshape(len(verts), -1)
    i_arr = np.array(h.m_BoneIndices, np.int64).reshape(len(verts), -1)
    tris = [np.array(t, np.int64).reshape(-1) for t in h.get_triangles()]
    bones = [b.read() for b in smr.m_Bones]
    bind = []
    for m in mesh.m_BindPose:
        bind.append(np.array([[m.e00, m.e01, m.e02, m.e03], [m.e10, m.e11, m.e12, m.e13],
                              [m.e20, m.e21, m.e22, m.e23], [m.e30, m.e31, m.e32, m.e33]]))
    skin = [world_matrix(b) @ bp for b, bp in zip(bones, bind)]
    pos = np.zeros_like(verts)
    nor = np.zeros_like(normals)
    for i in range(len(verts)):
        acc = np.zeros((4, 4))
        for idx, w in zip(i_arr[i], w_arr[i]):
            if w > 0:
                acc += skin[idx] * w
        pos[i] = (acc @ np.append(verts[i], 1.0))[:3]
        n = acc[:3, :3] @ normals[i]
        nor[i] = n / max(np.linalg.norm(n), 1e-9)
    # Unity's left-handed into the sandbox's right-handed: z negated (and the triangles' winding with it).
    pos[:, 2] *= -1
    nor[:, 2] *= -1
    tris = [t.reshape(-1, 3)[:, ::-1].reshape(-1) for t in tris]
    feet = pos[:, 1].min()
    pos[:, 1] -= feet
    bone_at = {}
    for b in bones:
        p = world_matrix(b)[:3, 3].copy()
        p[2] *= -1
        p[1] -= feet
        bone_at[b.m_GameObject.read().m_Name] = [round(float(v), 5) for v in p]
    np.savez_compressed(os.path.join(out, 'soldier.npz'), positions=pos.astype(np.float32), normals=nor.astype(np.float32),
                        uvs=uvs.astype(np.float32), **{f'indices{i}': t.astype(np.uint32) for i, t in enumerate(tris)})
    # The team uniforms: the two materials' main textures, from the shared file the prefab's material lives in.
    mats = {}
    shared = UnityPy.load(os.path.join(game, 'sharedassets0.assets'))
    for o in shared.objects:
        if o.type.name == 'Material':
            try:
                m = o.read()
            except Exception:
                continue
            if m.m_Name in ('Actor Blue', 'Actor Red'):
                tex = dict((k, v.m_Texture) for k, v in m.m_SavedProperties.m_TexEnvs).get('_MainTex')
                if tex is not None and tex.path_id:
                    img = tex.read().image
                    name = 'blue' if 'Blue' in m.m_Name else 'red'
                    img.save(os.path.join(out, name + '.png'))
                    mats[name] = m.m_Name
    info = {'source': path_of(smr.m_GameObject.read().m_Transform.read()), 'vertices': int(len(pos)),
            'height': round(float(pos[:, 1].max()), 4), 'bones': bone_at, 'uniforms': mats,
            'submeshes': len(tris), 'pose': 'as the prefab stores its bones'}
    json.dump(info, open(os.path.join(out, 'soldier.json'), 'w', encoding='utf-8'), indent=1)
    print(f"Soldier: {len(pos)} vertices, {info['height']:.2f} m tall, uniforms {sorted(mats)} -> {os.path.abspath(out)}")


if __name__ == '__main__':
    main()
