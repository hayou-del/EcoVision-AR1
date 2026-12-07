using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine.XR.ARFoundation;
public static class EcoVisionSetup {
 [MenuItem("EcoVision AR/Setup and Validate Complete Project")]
 public static void Setup(){
  const string scene="Assets/Scenes/MainARScene.unity";
  EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(scene,true)};
  PlayerSettings.productName="EcoVision AR";
  PlayerSettings.companyName="EcoVision University Team";
  PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS,"com.ecovisionar.university");
  PlayerSettings.iOS.cameraUsageDescription="EcoVision uses the camera to classify waste and place virtual recycling bins.";
  PlayerSettings.iOS.targetOSVersionString="15.0";
  PlayerSettings.defaultInterfaceOrientation=UIOrientation.Portrait;
  PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS,false);
  PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS,new[]{GraphicsDeviceType.Metal});
  AssetDatabase.SaveAssets();
  var s=EditorSceneManager.OpenScene(scene);
  if(Object.FindFirstObjectByType<ARCameraManager>()==null||Object.FindFirstObjectByType<ARRaycastManager>()==null||Object.FindFirstObjectByType<ARSession>()==null)Debug.LogError("AR scene missing required components.");
  else Debug.Log("EcoVision setup: AR components found. Build settings and Metal configured. Run device tests before presentation.");
  if(Resources.Load<Unity.InferenceEngine.ModelAsset>("EcoVision/waste_classifier")==null)Debug.LogError("ONNX classifier did not import.");
 }
}
