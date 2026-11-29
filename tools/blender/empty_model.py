"""Blender script: export an empty model (one transform named "model") for the procedural parts' configs.

Run: blender -b -noaudio --python-exit-code 1 -P tools/blender/empty_model.py -- <out.mu>
Needs the io_object_mu add-on. The procedural parts build their meshes at run time; KSP still wants a MODEL.
"""
import sys
import bpy

out = sys.argv[sys.argv.index('--') + 1]
for ob in list(bpy.data.objects):
    bpy.data.objects.remove(ob, do_unlink=True)
root = bpy.data.objects.new('model', None)
bpy.context.scene.collection.objects.link(root)
from io_object_mu.export_mu import export_object
mu = export_object(root, out)
for m in mu.messages:
    print('io_object_mu:', m)
print('Exported', out)
