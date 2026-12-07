using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
namespace EcoVision {
public class EcoVisionApp : MonoBehaviour {
 enum Page { Splash,Home,Scan,Confirm,Result,AR,Guide,History,Quiz,About }
 Page page=Page.Splash;
 WasteCatalog catalog; ScanLog log; WasteInference inference; WasteItem selected;
 string category="Unknown", error="", query=""; float confidence=-1; bool busy, contaminated, accepted, showAll;
 ARCameraManager cameraManager; ARRaycastManager raycast; ARPlaneManager planes; ARSession session;
 GameObject bin; Vector2 scroll; int question, score; string feedback=""; bool answered;
 GUIStyle title, body, button, card, small;
 readonly List<ARRaycastHit> hits=new();
 static readonly string[] Questions={"Can loose lithium batteries go in mixed recycling?","Should paper be clean and dry?","Are bin colors universal?","Can greasy cardboard contaminate clean paper?"};
 static readonly bool[] Answers={false,true,false,true};
 const string HistoryKey="EcoVision.History.v1";
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
 static void Bootstrap(){if(FindFirstObjectByType<EcoVisionApp>()==null && UnityEngine.SceneManagement.SceneManager.GetActiveScene().path=="Assets/Scenes/MainARScene.unity")new GameObject("EcoVision Application").AddComponent<EcoVisionApp>();}
 void Awake(){
  Application.targetFrameRate=30; Screen.sleepTimeout=SleepTimeout.NeverSleep;
  catalog=RecyclingKnowledge.Load();
  try{log=JsonUtility.FromJson<ScanLog>(PlayerPrefs.GetString(HistoryKey,"{}"));}catch{log=null;}
  if(log==null||log.records==null)log=new ScanLog();
  cameraManager=FindFirstObjectByType<ARCameraManager>(); raycast=FindFirstObjectByType<ARRaycastManager>(); planes=FindFirstObjectByType<ARPlaneManager>(); session=FindFirstObjectByType<ARSession>();
  foreach(var legacy in FindObjectsByType<ARBinPlacement>(FindObjectsSortMode.None))legacy.enabled=false;
  foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))canvas.enabled=false;
  if(planes!=null)planes.requestedDetectionMode=PlaneDetectionMode.Horizontal;
  StartCoroutine(Splash());
 }
 IEnumerator Splash(){yield return new WaitForSeconds(1); Go(Page.Home);}
 void Go(Page p){if(busy)return; page=p; scroll=Vector2.zero; error=""; if(p!=Page.AR&&bin!=null){Destroy(bin);bin=null;} if(planes!=null){planes.enabled=p==Page.AR;foreach(var plane in planes.trackables)plane.gameObject.SetActive(p==Page.AR);} }
 void StartScan(){category="Unknown";confidence=-1;selected=null;query="";showAll=false;Go(Page.Scan);StartCoroutine(Permission());}
 IEnumerator Permission(){if(!Application.HasUserAuthorization(UserAuthorization.WebCam))yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);if(!Application.HasUserAuthorization(UserAuthorization.WebCam))error="Camera permission denied. Enable camera access in iPhone Settings.";}
 IEnumerator Scan(){
  if(busy)yield break; busy=true;error="";yield return null;
  Texture2D texture=null;
  try{
   if(cameraManager==null||!cameraManager.TryAcquireLatestCpuImage(out var image))throw new InvalidOperationException("Camera frame unavailable. Allow camera access, wait for tracking, then retry.");
   using(image){
    int side=Math.Min(image.width,image.height);
    var parameters=new XRCpuImage.ConversionParams{inputRect=new RectInt((image.width-side)/2,(image.height-side)/2,side,side),outputDimensions=new Vector2Int(224,224),outputFormat=TextureFormat.RGBA32,transformation=XRCpuImage.Transformation.MirrorY};
    texture=new Texture2D(224,224,TextureFormat.RGBA32,false,false);
    var raw=texture.GetRawTextureData<byte>(); image.Convert(parameters,raw); texture.Apply();
   }
   inference??=new WasteInference();
   (category,confidence)=inference.Predict(texture);
   busy=false;Go(Page.Confirm);
  }catch(Exception e){error=e.Message;Debug.LogWarning(e); }
  finally{if(texture!=null)Destroy(texture);busy=false;}
 }
 void Choose(WasteItem item){selected=item;contaminated=false;accepted=false;Go(Page.Result);}
 void Save(){
  if(selected==null)return;
  log.records.Insert(0,new ScanRecord{date=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),category=category,item=selected.name,status=RecyclingKnowledge.Status(selected,contaminated,accepted),confidence=confidence,instructions=RecyclingKnowledge.Guidance(selected)});
  if(log.records.Count>100)log.records.RemoveAt(100); Persist();error="Saved to history.";
 }
 void Persist(){PlayerPrefs.SetString(HistoryKey,JsonUtility.ToJson(log));PlayerPrefs.Save();}
 void OnDestroy(){inference?.Dispose();}
 void Update(){
  if(page!=Page.AR||raycast==null)return;
  if(planes!=null)foreach(var plane in planes.trackables)if(plane.GetComponent<PlaneOutline>()==null)plane.gameObject.AddComponent<PlaneOutline>();
  if(Touchscreen.current==null)return;
  var t=Touchscreen.current.primaryTouch;
  if(!t.press.wasPressedThisFrame)return;
  Vector2 pos=t.position.ReadValue(); if(pos.y<Screen.height*.27f||pos.y>Screen.height*.82f)return;
  if(raycast.Raycast(pos,hits,TrackableType.PlaneWithinPolygon)){
   if(bin==null)bin=CreateBin();
   bin.transform.SetPositionAndRotation(hits[0].pose.position,hits[0].pose.rotation);
  }
 }
 GameObject CreateBin(){
  var root=new GameObject("EcoVision | "+selected.category);
  var mat=new Material(Shader.Find("Standard")??Shader.Find("Universal Render Pipeline/Lit"));
  var status=RecyclingKnowledge.Status(selected,contaminated,accepted);
  mat.color=status=="Special collection required"?new Color(.75f,.3f,.12f):status=="Non-recyclable"?new Color(.32f,.35f,.34f):new Color(.13f,.48f,.29f);
  void Part(Vector3 pos,Vector3 scale){var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.transform.SetParent(root.transform,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=mat;}
  Part(new Vector3(0,.25f,0),new Vector3(.34f,.5f,.34f));Part(new Vector3(0,.52f,0),new Vector3(.39f,.055f,.39f));
  var label=new GameObject("Category label");label.transform.SetParent(root.transform,false);label.transform.localPosition=new Vector3(0,.32f,-.18f);var text=label.AddComponent<TextMesh>();text.text=status=="Special collection required"?"Special collection":status=="Non-recyclable"?"Residual":selected.category; text.anchor=TextAnchor.MiddleCenter;text.characterSize=.028f;text.fontSize=48;text.color=Color.white;
  return root;
 }
 void Styles(){
  Color green=new Color(.08f,.39f,.25f), ink=new Color(.10f,.20f,.16f);
  title=new GUIStyle(GUI.skin.label){fontSize=35,fontStyle=FontStyle.Bold,wordWrap=true};title.normal.textColor=green;
  body=new GUIStyle(GUI.skin.label){fontSize=22,wordWrap=true};body.normal.textColor=ink;
  small=new GUIStyle(body){fontSize=18};
  button=new GUIStyle(GUI.skin.button){fontSize=23,fontStyle=FontStyle.Bold,wordWrap=true,padding=new RectOffset(15,15,12,12)};button.normal.textColor=Color.white;button.normal.background=Texture(green);button.hover.background=button.normal.background;button.active.background=Texture(new Color(.04f,.25f,.15f));button.hover.textColor=Color.white;button.active.textColor=Color.white;
  card=new GUIStyle(GUI.skin.box){padding=new RectOffset(16,16,16,16)};card.normal.background=Texture(new Color(.94f,.97f,.94f));
 }
 Texture2D Texture(Color c){var t=new Texture2D(1,1);t.SetPixel(0,0,c);t.Apply();return t;}
 void B(string text,Action action){if(GUILayout.Button(text,button,GUILayout.MinHeight(54)))action();}
 void T(string text)=>GUILayout.Label(text,body);
 void Header(string text){GUILayout.Label("ECOVISION  /  AR",small);GUILayout.Label(text,title);GUILayout.Space(10);}
 void OnGUI(){
  if(title==null)Styles();
  float scale=Math.Min(Screen.width/440f,Screen.height/750f);GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(scale,scale,1));
  var safe=Screen.safeArea;var r=new Rect(safe.x/scale,(Screen.height-safe.yMax)/scale,safe.width/scale,safe.height/scale);
  bool live=page==Page.Scan||page==Page.AR;
  if(!live){GUI.color=new Color(.98f,.99f,.97f);GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=Color.white;}
  GUILayout.BeginArea(new Rect(r.x+12,r.y+8,r.width-24,r.height-16));
  if(live){GUILayout.BeginVertical(card);Header(page==Page.Scan?"Scan an item":"Place the recycling bin");T(page==Page.Scan?"Center one object in the camera.":"Move slowly, then tap a detected horizontal surface.");GUILayout.EndVertical();GUILayout.FlexibleSpace();
    if(page==Page.Scan){GUI.Box(new Rect((r.width-24)*.12f,r.height*.25f,(r.width-24)*.76f,r.height*.33f),"");}
    GUILayout.BeginVertical(card);
    if(page==Page.Scan){if(busy)T("Analyzing image...");else B("Scan now",()=>StartCoroutine(Scan()));B("Choose manually (not AI)",()=>{category="Unknown";confidence=-1;Go(Page.Confirm);});}
    else{T(selected.category+" • "+selected.collection);T("Tracking: "+ARSession.state);B("Reset placement",()=>{if(bin!=null)Destroy(bin);bin=null;});B("Non-AR instructions",()=>Go(Page.Result));}
    if(error!="")T(error);B("Back",()=>Go(page==Page.AR?Page.Result:Page.Home));GUILayout.EndVertical();GUILayout.EndArea();return;
  }
  scroll=GUILayout.BeginScrollView(scroll);
  switch(page){
   case Page.Splash:Header("Recycle smarter.");T("Loading your offline guide...");break;
   case Page.Home:Header("Recycle smarter.");T("Identify materials, confirm the item, and discover the right disposal route.");B("Start scan",StartScan);B("Recycling guide",()=>Go(Page.Guide));B("Scan history",()=>Go(Page.History));B("Educational quiz",()=>{question=score=0;answered=false;feedback="";Go(Page.Quiz);});B("About",()=>Go(Page.About));break;
   case Page.Confirm:Header("Confirm the item");T(confidence<0?"Manual selection — no AI result":$"AI: {category} • {confidence:P0} model score. Not an object identity.");T("Choose the exact item, including hazardous items. The classifier cannot identify all materials.");query=GUILayout.TextField(query,GUILayout.Height(40));foreach(var item in catalog.items.Where(i=>(query.Length==0?showAll||category=="Unknown"||i.category==category||i.category=="Special":i.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)))B(item.name,()=>Choose(item));B("Show all items",()=>{showAll=true;query="";});B("Scan again",StartScan);break;
   case Page.Result:Header(selected.name);T(confidence<0?"Manual selection":$"AI material: {category} • {confidence:P0}");T("Confirmed item: "+selected.category);contaminated=GUILayout.Toggle(contaminated," Item is contaminated");accepted=GUILayout.Toggle(accepted," Local collector accepts this item");GUILayout.BeginVertical(card);T(RecyclingKnowledge.Status(selected,contaminated,accepted));T(RecyclingKnowledge.Guidance(selected));GUILayout.EndVertical();B("Save to history",Save);B("View in AR",()=>Go(Page.AR));B("Scan again",StartScan);B("Home",()=>Go(Page.Home));break;
   case Page.Guide:Header("Recycling guide");query=GUILayout.TextField(query,GUILayout.Height(40));foreach(var item in catalog.items.Where(i=>i.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||i.category.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))B(item.name+" / "+item.category,()=>{category="Unknown";confidence=-1;Choose(item);});B("Home",()=>Go(Page.Home));break;
   case Page.History:Header("Scan history");if(log.records.Count==0)T("No saved scans yet.");foreach(var record in log.records){GUILayout.BeginVertical(card);T(record.date+"  •  "+record.item);T(record.status+" / "+record.category);T(record.instructions);GUILayout.EndVertical();}B("Clear history",()=>{if(error=="Tap Clear history again to confirm."){log.records.Clear();Persist();error="History cleared.";}else error="Tap Clear history again to confirm.";});B("Home",()=>Go(Page.Home));break;
   case Page.Quiz:Header("Eco quiz");if(question>=Questions.Length){T($"Score: {score}/{Questions.Length}");B("Home",()=>Go(Page.Home));break;}T($"{question+1}/{Questions.Length}  {Questions[question]}");if(!answered){B("Yes",()=>Answer(true));B("No",()=>Answer(false));}else{T(feedback);B("Next",()=>{question++;answered=false;});}B("Home",()=>Go(Page.Home));break;
   case Page.About:Header("EcoVision AR");T("University project • Offline recycling education\nUnity 6 / C# / AR Foundation / ARKit / Unity Inference Engine\nMobileNetV3-Small: Divyansh Shukla (MIT). Four material classes; real-world reliability is limited.\nAlways confirm local collection rules in Morocco or your municipality.");B("Home",()=>Go(Page.Home));break;
  }
  if(error!="")T(error);GUILayout.EndScrollView();GUILayout.EndArea();
 }
 void Answer(bool value){answered=true;bool correct=value==Answers[question];if(correct)score++;feedback=correct?"Correct!":"Not quite. The correct answer is "+(Answers[question]?"yes.":"no.");}
}
}
