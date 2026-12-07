"""Run from project root with python; optional pip install onnx onnxruntime numpy."""
import json, pathlib, unittest
ROOT=pathlib.Path(__file__).resolve().parents[1]
class ProjectTests(unittest.TestCase):
 def test_catalog(self):
  items=json.loads((ROOT/'Assets/Resources/EcoVision/catalog.json').read_text())['items']
  self.assertGreaterEqual(len(items),30)
  self.assertEqual(len(items),len({i['name'] for i in items}))
  for i in items:
   self.assertTrue(all(i.get(k) for k in ['name','category','status','reason','preparation','collection','mistake','benefit','safety','alternative']))
  for n in ['AA battery','Lithium battery','Old phone','Broken glass','Expired medicine']:
   self.assertEqual(next(i for i in items if i['name']==n)['status'],'Special collection required')
 def test_scene(self):
  p=ROOT/'Assets/Scenes/MainARScene.unity'
  for name in ['ARCameraManager','ARPlaneManager','ARRaycastManager','ARSession','XROrigin']:
   self.assertIn(name,p.read_text())
  self.assertIn('Assets/Scenes/MainARScene.unity',(ROOT/'ProjectSettings/EditorBuildSettings.asset').read_text())
 def test_model(self):
  import onnx, onnxruntime as ort, numpy as np
  p=str(ROOT/'Assets/Resources/EcoVision/waste_classifier.onnx')
  onnx.checker.check_model(onnx.load(p))
  s=ort.InferenceSession(p,providers=['CPUExecutionProvider'])
  self.assertEqual(s.get_inputs()[0].shape[1:],[3,224,224])
  a=s.run(None,{s.get_inputs()[0].name:np.zeros((1,3,224,224),dtype=np.float32)})[0]
  self.assertEqual(a.shape,(1,4));self.assertTrue(np.isfinite(a).all())
if __name__=='__main__':unittest.main()
