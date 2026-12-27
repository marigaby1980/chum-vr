#!/usr/bin/env python3
"""Write Unity .meta files with predictable GUIDs, so hand-written materials and scenes can reference assets by GUID.

  guid = md5(project-relative path, forward slashes, no trailing slash), lowercase hex

Existing .meta files are never touched. Models (.glb) and audio are left to Unity: nothing references them by GUID and
our own importer picks their settings. Texture settings follow the suffix rules in Docs/ASSETS.md; the editor's texture
postprocessor enforces the same rules, this only makes the very first import right.

  gen_meta.py [--check]     --check lists what would be written and any stale .meta files
"""
import hashlib, os, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SKIP_EXT = {".glb", ".wav", ".ogg", ".meta", ".blend"}
TAIL = "  userData: \n  assetBundleName: \n  assetBundleVariant: \n"

def guid(rel): return hashlib.md5(rel.encode()).hexdigest()

def simple(importer, extra=""): return f"{importer}:\n  externalObjects: {{}}\n{extra}{TAIL}"

def platform(target, fmt=-1, compression=1, overridden=0, size=2048):
    return (f"  - serializedVersion: 4\n    buildTarget: {target}\n    maxTextureSize: {size}\n    resizeAlgorithm: 0\n    textureFormat: {fmt}\n"
            f"    textureCompression: {compression}\n    compressionQuality: 50\n    crunchedCompression: 0\n    allowsAlphaSplitting: 0\n    overridden: {overridden}\n"
            "    ignorePlatformSupport: 0\n    androidETC2FallbackOverride: 0\n    forceMaximumCompressionQuality_BC6H_BC7: 0\n")

RGBA32, BC7, ASTC5, ASTC6 = 4, 25, 49, 50   # UnityEditor.TextureImporterFormat

def texture(rel):
    stem = Path(rel).stem
    normal, mask = stem.endswith("_N"), stem.endswith("_M")
    ui, icon, creature = "/Textures/Ui/" in rel, "/Textures/Icons/" in rel, "/Textures/Creatures/" in rel
    app = "/Chum/Icon/" in rel           # the app's own icon: resized by the build, so it goes in untouched
    # Our shaders unpack normals as rgb * 2 - 1 and the props are packed into texture arrays, so normal maps stay plain
    # linear textures: Unity's NormalMap type would swizzle the channels on some platforms.
    linear = normal or mask or ui or "/Materials/Fx/" in rel
    wrap = 1 if ui or icon or creature or app else 0
    kind = 10 if ui else 0
    size = 1024 if "/Textures/Props/" in rel or "/Textures/Terrain/" in rel else 2048
    if ui or app: plats = platform("DefaultTexturePlatform", compression=0)
    elif rel.endswith("/Fx/noise.png"):
        # Four noises that have nothing to do with each other: no block format can hold that, and blood on the glass, which blows it up, shows every block.
        plats = platform("DefaultTexturePlatform", compression=0) + platform("Standalone", RGBA32, 0, 1) + platform("Android", RGBA32, 0, 1)
    else:
        plats = (platform("DefaultTexturePlatform", compression=2, size=size) + platform("Standalone", BC7, 2, 1, size)
                 + platform("Android", ASTC5 if normal else ASTC6, 2, 1, size))
    return f"""TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: {0 if app else 1}
    sRGBTexture: {0 if linear else 1}
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: {size}
  textureSettings:
    serializedVersion: 2
    filterMode: 2
    aniso: {1 if ui or icon else 8}
    mipBias: 0
    wrapU: {wrap}
    wrapV: {wrap}
    wrapW: {wrap}
  nPOTScale: 1
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: {1 if icon or app else 0}
  spriteTessellationDetail: -1
  textureType: {kind}
  textureShape: 1
  singleChannelComponent: {1 if ui else 0}
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
{plats}  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData: 
    physicsShape: []
    bones: []
    spriteID: 
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
{TAIL}"""

def body(rel, is_dir):
    if is_dir: return "folderAsset: yes\n" + simple("DefaultImporter")
    ext = Path(rel).suffix.lower()
    if ext == ".cs": return simple("MonoImporter", "  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n")
    if ext == ".shader": return simple("ShaderImporter", "  defaultTextures: []\n  nonModifiableTextures: []\n")
    if ext in (".hlsl", ".cginc"): return simple("ShaderIncludeImporter")
    if ext == ".asmdef": return simple("AssemblyDefinitionImporter")
    if ext in (".mat", ".asset"): return simple("NativeFormatImporter", f"  mainObjectFileID: {2100000 if ext == '.mat' else 11400000}\n")
    if ext in (".png", ".jpg", ".jpeg"): return texture(rel)
    if ext in (".txt", ".bytes", ".json", ".md", ".xml"): return simple("TextScriptImporter")
    return simple("DefaultImporter")

def main():
    check, wrote, stale = "--check" in sys.argv, [], []
    for dp, dn, fn in os.walk(ROOT / "Assets"):
        dn[:] = sorted(d for d in dn if not d.endswith("~") and not d.startswith("."))
        for name, is_dir in [(d, True) for d in dn] + [(f, False) for f in sorted(fn)]:
            p = Path(dp) / name; rel = p.relative_to(ROOT).as_posix()
            if name.startswith(".") or name.endswith("~"): continue
            if name.endswith(".meta"):
                if not Path(str(p)[:-5]).exists(): stale.append(rel)
                continue
            if not is_dir and p.suffix.lower() in SKIP_EXT: continue
            m = Path(str(p) + ".meta")
            if m.exists(): continue
            wrote.append(rel)
            if not check: m.write_text(f"fileFormatVersion: 2\nguid: {guid(rel)}\n{body(rel, is_dir)}")
    print(f"{'would write' if check else 'wrote'} {len(wrote)} .meta files" + (f"; stale: {', '.join(stale)}" if stale else ""))

if __name__ == "__main__": main()
