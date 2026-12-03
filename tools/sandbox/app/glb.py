"""Reads the .glb files the mod's sandbox export writes (src/Weapons/SandboxExport.cs): one node per drawn renderer,
vertices already in gun space (right-handed), materials with an optional embedded PNG."""
import io
import json
import struct

import numpy as np
from PIL import Image

COMPONENTS = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}
SIZES = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}


class Material:
    def __init__(self, name, color, image, blend, double):
        self.name = name
        self.color = color  # rgba floats
        self.image = image  # PIL RGBA image or None
        self.blend = blend
        self.double = double


class Primitive:
    def __init__(self, positions, normals, uvs, indices, material):
        self.positions = positions  # (n, 3) float32
        self.normals = normals
        self.uvs = uvs  # (n, 2) or None
        self.indices = indices  # (m,) uint32
        self.material = material


class Node:
    def __init__(self, name, path, primitives):
        self.name = name
        self.path = path  # "0/3/1": the transform's child-index path in the weapon (matches rig.json's part paths)
        self.primitives = primitives
        # Only the vertices its triangles use: a skinned gun's parts (split per bone) share the whole mesh's vertex list, and
        # each took the whole gun's box (review B7#0: the nearest part and the hand's contact were wrong on them).
        used = [p.positions[np.unique(p.indices)] if len(p.indices) else p.positions for p in primitives]
        allp = np.concatenate(used) if used else np.zeros((0, 3), np.float32)
        self.bmin = allp.min(axis=0) if len(allp) else np.zeros(3)
        self.bmax = allp.max(axis=0) if len(allp) else np.zeros(3)
        self.stand_in = name.startswith('[stand-in] ')

    @property
    def short(self):
        n = self.name[len('[stand-in] '):] if self.stand_in else self.name
        return n.split('/')[-1]

    def triangles(self):
        """All triangles (n, 3, 3) in gun space, for picking."""
        out = [p.positions[p.indices.reshape(-1, 3)] for p in self.primitives if len(p.indices) and len(p.indices) % 3 == 0]  # (not whole triangles: left out, not a numpy throw)
        return np.concatenate(out).astype(np.float64) if out else np.zeros((0, 3, 3))


def load(path):
    data = open(path, 'rb').read()
    magic, version, length = struct.unpack_from('<III', data, 0)
    if magic != 0x46546C67:
        raise ValueError('not a glb file')
    off = 12
    js = None
    binary = b''
    while off < length:
        clen, ctype = struct.unpack_from('<II', data, off)
        chunk = data[off + 8: off + 8 + clen]
        if ctype == 0x4E4F534A:
            js = json.loads(chunk.decode('utf-8'))
        elif ctype == 0x004E4942:
            binary = chunk
        off += 8 + clen
    if js is None:
        raise ValueError('glb without json')

    views = js.get('bufferViews', [])

    def view_bytes(i):
        v = views[i]
        o = v.get('byteOffset', 0)
        return binary[o: o + v['byteLength']]

    def accessor(i):
        # (The accessor's own offset, an interleaved view's stride, normalised integers and a view-less (all zero) accessor:
        # read as packed from the view's start, an outside GLB gave wrong vertices or a KeyError; sandbox scout, 2026-12-01.
        # The mod's own export uses none of them.)
        a = js['accessors'][i]
        dtype = np.dtype(COMPONENTS[a['componentType']])
        n = SIZES[a['type']]
        count = a['count']
        if a.get('bufferView') is None:
            arr = np.zeros((count, n), dtype)
        else:
            v = views[a['bufferView']]
            base = v.get('byteOffset', 0) + a.get('byteOffset', 0)
            stride = v.get('byteStride') or dtype.itemsize * n
            if stride == dtype.itemsize * n:
                arr = np.frombuffer(binary, dtype=dtype, count=count * n, offset=base).reshape(count, n)
            else:
                if count > 0 and base + (count - 1) * stride + dtype.itemsize * n > len(binary):
                    raise ValueError(f'accessor {i} reaches past the binary chunk')  # (as_strided read past it: a cut-off file; sandbox scout)
                arr = np.lib.stride_tricks.as_strided(np.frombuffer(binary, dtype=np.uint8, offset=base),
                                                      shape=(count, dtype.itemsize * n), strides=(stride, 1)).copy().view(dtype).reshape(count, n)
        if a.get('normalized') and dtype.kind in 'iu':
            arr = np.maximum(arr.astype(np.float32) / np.iinfo(dtype).max, -1.0)
        return arr.reshape(count, n) if n > 1 else arr.reshape(count)

    images = []
    for img in js.get('images', []):
        try:
            images.append(Image.open(io.BytesIO(view_bytes(img['bufferView']))).convert('RGBA'))
        except Exception:
            images.append(None)
    textures = [images[t['source']] if t.get('source') is not None and t['source'] < len(images) else None for t in js.get('textures', [])]
    materials = []
    for m in js.get('materials', []):
        pbr = m.get('pbrMetallicRoughness', {})
        tex = pbr.get('baseColorTexture')
        materials.append(Material(m.get('name', ''), tuple(pbr.get('baseColorFactor', [0.7, 0.7, 0.7, 1])),
                                  textures[tex['index']] if tex and tex['index'] < len(textures) else None,
                                  m.get('alphaMode') == 'BLEND', bool(m.get('doubleSided'))))
    default = Material('default', (0.7, 0.7, 0.7, 1), None, False, False)
    nodes = []
    for n in js.get('nodes', []):
        if n.get('mesh') is None:
            continue  # (a group or camera node: no parts of its own; it was a KeyError)
        mesh = js['meshes'][n['mesh']]
        prims = []
        for p in mesh['primitives']:
            if p.get('mode', 4) != 4:
                continue  # (lines, points, strips: not triangles; picking reshaped their indices by 3 and threw)
            at = p['attributes']
            pos = accessor(at['POSITION']).astype(np.float32)
            nor = accessor(at['NORMAL']).astype(np.float32) if 'NORMAL' in at else np.tile([0, 1, 0], (len(pos), 1)).astype(np.float32)
            uv = accessor(at['TEXCOORD_0']).astype(np.float32) if 'TEXCOORD_0' in at else None
            idx = accessor(p['indices']).astype(np.uint32) if 'indices' in p else np.arange(len(pos), dtype=np.uint32)
            mat = materials[p['material']] if p.get('material') is not None and p['material'] < len(materials) else default
            prims.append(Primitive(pos, nor, uv, idx, mat))
        nodes.append(Node(n.get('name', 'part'), (n.get('extras') or {}).get('path', ''), prims))
    return nodes
