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
 string category="Unknown", error="", query=""; float confidence=-1; bool busy, contaminated, accepted, showAll, permissionPending;
 string city="Tangier"; int collectionChoice; bool saved;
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
  catalog=RecyclingKnowledge.Load(); city=PlayerPrefs.GetString("EcoVision.City","Tangier");
  try{log=JsonUtility.FromJson<ScanLog>(PlayerPrefs.GetString(HistoryKey,"{}"));}catch{log=null;}
  if(log==null||log.records==null)log=new ScanLog();
  cameraManager=FindFirstObjectByType<ARCameraManager>(); raycast=FindFirstObjectByType<ARRaycastManager>(); planes=FindFirstObjectByType<ARPlaneManager>(); session=FindFirstObjectByType<ARSession>();
  foreach(var legacy in FindObjectsByType<ARBinPlacement>(FindObjectsSortMode.None))legacy.enabled=false;
  foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))canvas.enabled=false;
  if(planes!=null)planes.requestedDetectionMode=PlaneDetectionMode.Horizontal;
  StartCoroutine(Splash());
 }
 IEnumerator Splash(){yield return new WaitForSeconds(1); Go(Page.Home);}
 void Go(Page p){if(busy||permissionPending)return; page=p; scroll=Vector2.zero; error=""; if(p!=Page.AR&&bin!=null){Destroy(bin);bin=null;} if(planes!=null){planes.enabled=p==Page.AR;foreach(var plane in planes.trackables)plane.gameObject.SetActive(p==Page.AR);} }
 void StartScan(){if(busy||permissionPending)return;category="Unknown";confidence=-1;selected=null;query="";showAll=false;Go(Page.Scan);StartCoroutine(Permission());}
 IEnumerator Permission(){
  permissionPending=true;
  // ARKit can already supply frames even when the legacy WebCam authorization query is stale.
  if(cameraManager!=null && cameraManager.permissionGranted){permissionPending=false;yield break;}
  if(!Application.HasUserAuthorization(UserAuthorization.WebCam))yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
  permissionPending=false;
 }
 void OnApplicationFocus(bool focused){if(focused&&page==Page.Scan)error="";}

 IEnumerator Scan(){
  if(busy||permissionPending)yield break; busy=true;error="";yield return null;
  // Wait for a real AR camera frame; do not gate acquisition on WebCam authorization.
  float deadline=Time.realtimeSinceStartup+3f;
  XRCpuImage frame=default; bool acquired=false;
  while(Time.realtimeSinceStartup<deadline){
   if(cameraManager!=null && cameraManager.TryAcquireLatestCpuImage(out frame)){acquired=true;break;}
   yield return null;
  }
  if(!acquired){busy=false;error=cameraManager!=null&&cameraManager.permissionGranted?"Camera warming up. Move slowly in good light and retry.":"No camera frame. Check camera access in Settings, then retry.";yield break;}
  Texture2D texture=null;
  try{
   using(var image=frame){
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
 void Choose(WasteItem item){selected=item;contaminated=false;accepted=false;collectionChoice=0;saved=false;Go(Page.Result);}
 void Save(){
  if(selected==null||saved)return; saved=true;
  log.records.Insert(0,new ScanRecord{date=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),category=selected.category,item=selected.name,status=RecyclingKnowledge.Status(selected,contaminated,accepted),confidence=confidence,instructions=RecyclingKnowledge.Guidance(selected)+"\n"+LocalRoute()});
  if(log.records.Count>100)log.records.RemoveAt(100); Persist();error="Saved to history.";
 }
 string LocalRoute(){
  if(selected==null)return "";
  if(selected.status=="Special collection required")return city+": contact the municipality or an authorized specialist; never mix with ordinary waste.";
  if(selected.status=="Non-recyclable")return city+": check specialist options; otherwise use ordinary household collection.";
  if(collectionChoice==1)return city+": use only the confirmed collection route for this material.";
  if(collectionChoice==2)return city+": no confirmed separate collection. Keep clean recyclables separate if a collector can take them; otherwise follow municipal household collection. Do not dump or burn.";
  return city+": local acceptance is not verified. Ask the municipality or collection operator before sorting.";
 }
 void CityPicker(){
  T("Your city • "+city);
  foreach(var c in new[]{"Tangier","Rabat","Casablanca","Other / Morocco"})if(city!=c)B(c,()=>{city=c;PlayerPrefs.SetString("EcoVision.City",city);PlayerPrefs.Save();});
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
  Part(new Vector3(0,.56f,0),new Vector3(.12f,.04f,.04f));
  Part(new Vector3(-.14f,.035f,.13f),new Vector3(.075f,.07f,.075f));Part(new Vector3(.14f,.035f,.13f),new Vector3(.075f,.07f,.075f));
  var label=new GameObject("Category label");label.transform.SetParent(root.transform,false);label.transform.localPosition=new Vector3(0,.32f,-.18f);var text=label.AddComponent<TextMesh>();text.text=status=="Special collection required"?"Special collection":status=="Non-recyclable"?"Residual":selected.category; text.anchor=TextAnchor.MiddleCenter;text.characterSize=.028f;text.fontSize=48;text.color=Color.white;
  return root;
 }
 void DrawFrame(Rect r){
  GUI.color=new Color(.65f,1f,.76f);float n=24,t=3;
  foreach(float x in new[]{r.x,r.xMax-n})foreach(float y in new[]{r.y,r.yMax-t})GUI.DrawTexture(new Rect(x,y,n,t),Texture2D.whiteTexture);
  foreach(float x in new[]{r.x,r.xMax-t})foreach(float y in new[]{r.y,r.yMax-n})GUI.DrawTexture(new Rect(x,y,t,n),Texture2D.whiteTexture);
  GUI.color=Color.white;
 }
 Texture2D Rounded(Color color){
  const int n=48;const float radius=12;var tex=new Texture2D(n,n,TextureFormat.RGBA32,false);
  for(int y=0;y<n;y++)for(int x=0;x<n;x++){float dx=Mathf.Max(radius-x-0.5f,x+0.5f-(n-radius));float dy=Mathf.Max(radius-y-0.5f,y+0.5f-(n-radius));float a=Mathf.Clamp01(radius-Mathf.Sqrt(Mathf.Max(0,dx)*Mathf.Max(0,dx)+Mathf.Max(0,dy)*Mathf.Max(0,dy)));tex.SetPixel(x,y,new Color(color.r,color.g,color.b,a));}
  tex.Apply();return tex;
 }
 void Styles(){
  Color green=new Color(.08f,.39f,.25f), ink=new Color(.10f,.20f,.16f);
  title=new GUIStyle(GUI.skin.label){fontSize=32,fontStyle=FontStyle.Bold,wordWrap=true};title.normal.textColor=green;
  body=new GUIStyle(GUI.skin.label){fontSize=19,wordWrap=true};body.normal.textColor=ink;
  small=new GUIStyle(body){fontSize=18};
  button=new GUIStyle(GUI.skin.button){fontSize=20,fontStyle=FontStyle.Bold,wordWrap=true,padding=new RectOffset(15,15,12,12)};button.normal.textColor=Color.white;button.border=new RectOffset(14,14,14,14);button.normal.background=Rounded(green);button.hover.background=button.normal.background;button.active.background=Rounded(new Color(.04f,.25f,.15f));button.hover.textColor=Color.white;button.active.textColor=Color.white;
  card=new GUIStyle(GUI.skin.box){padding=new RectOffset(16,16,16,16)};card.border=new RectOffset(14,14,14,14);card.normal.background=Rounded(new Color(.94f,.97f,.94f));
 }
 Texture2D Texture(Color c){var t=new Texture2D(1,1);t.SetPixel(0,0,c);t.Apply();return t;}
 void B(string text,Action action){GUILayout.Space(5);if(GUILayout.Button(text,button,GUILayout.MinHeight(52)))action();}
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
    if(page==Page.Scan){DrawFrame(new Rect((r.width-24)*.12f,r.height*.25f,(r.width-24)*.76f,r.height*.33f));}
    GUILayout.BeginVertical(card);
    if(page==Page.Scan){if(busy)T("Analyzing image...");else if(permissionPending)T("Waiting for camera access...");else B("Scan now",()=>StartCoroutine(Scan()));B("Find item manually (no AI)",()=>{category="Unknown";confidence=-1;Go(Page.Confirm);});}
    else{T("Illustrative sorting route — not an actual local bin.");T(selected.category+" • "+selected.collection);T("Tracking: "+ARSession.state);B("Reset placement",()=>{if(bin!=null)Destroy(bin);bin=null;});B("Non-AR instructions",()=>Go(Page.Result));}
    if(error!="")T(error);B("Back",()=>Go(page==Page.AR?Page.Result:Page.Home));GUILayout.EndVertical();GUILayout.EndArea();return;
  }
  scroll=GUILayout.BeginScrollView(scroll);
  switch(page){
   case Page.Splash:Header("Recycle smarter.");T("Loading your offline guide...");break;
   case Page.Home:Header("Small acts. Cleaner Morocco.");GUILayout.BeginVertical(card);T("MOROCCO  /  "+city);T("Scan everyday waste and learn what to do with it — even without a recycling bin nearby.");B("Start AI scan",StartScan);GUILayout.EndVertical();GUILayout.Space(10);B("Recycling guide",()=>{query="";Go(Page.Guide);});B("Scan history",()=>Go(Page.History));B("Educational quiz",()=>{question=score=0;answered=false;feedback="";Go(Page.Quiz);});B("About & city settings",()=>Go(Page.About));break;
   case Page.Confirm:Header("Confirm the item");T(confidence<0?"Manual selection — no AI result":$"AI: {category} • {confidence:P0} model score. Not an object identity.");T("Confirm the item yourself. The AI recognizes only metal, plastic, glass and organic materials; its score can be wrong. Paper, cardboard and hazardous objects need manual confirmation.");T("Search by item name, or show all materials.");query=GUILayout.TextField(query,GUILayout.Height(40));B("Show all materials",()=>{showAll=true;query="";});foreach(var item in catalog.items.Where(i=>(query.Length==0?showAll||category=="Unknown"||i.category==category||i.category=="Special":i.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)))B(item.name,()=>Choose(item));B("Scan again",StartScan);break;
   case Page.Result:Header(selected.name);T(confidence<0?"Manual selection":$"AI material: {category} • {confidence:P0}");T("Confirmed item: "+selected.category);if(saved)T("Saved. Rescan to create a new history entry.");T("1 / Is the item dirty or does it contain food?");
   bool dirty=GUILayout.Toggle(contaminated," Yes, food or dirt remains");if(dirty!=contaminated)saved=false;contaminated=dirty;int oldChoice=collectionChoice;
   T("2 / Is separate collection available in "+city+"?");
   if(GUILayout.Toggle(collectionChoice==0," I do not know"))collectionChoice=0;
   if(GUILayout.Toggle(collectionChoice==1," Yes, collector accepts this item"))collectionChoice=1;
   if(GUILayout.Toggle(collectionChoice==2," No separate collection available"))collectionChoice=2;
   accepted=collectionChoice==1;if(oldChoice!=collectionChoice)saved=false;GUILayout.BeginVertical(card);T(RecyclingKnowledge.Status(selected,contaminated,accepted));T(RecyclingKnowledge.Guidance(selected));T(LocalRoute());GUILayout.EndVertical();B(saved?"Saved to history":"Save to history",Save);B("See sorting example in AR",()=>Go(Page.AR));B("Scan again",StartScan);B("Home",()=>Go(Page.Home));break;
   case Page.Guide:Header("Recycling guide");query=GUILayout.TextField(query,GUILayout.Height(40));foreach(var item in catalog.items.Where(i=>i.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||i.category.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))B(item.name+" / "+item.category,()=>{category="Unknown";confidence=-1;Choose(item);});B("Home",()=>Go(Page.Home));break;
   case Page.History:Header("Scan history");if(log.records.Count==0)T("No saved scans yet.");foreach(var record in log.records){GUILayout.BeginVertical(card);T(record.date+"  •  "+record.item);T(record.status+" / "+record.category);T(record.instructions);GUILayout.EndVertical();}B("Clear history",()=>{if(error=="Tap Clear history again to confirm."){log.records.Clear();Persist();error="History cleared.";}else error="Tap Clear history again to confirm.";});B("Home",()=>Go(Page.Home));break;
   case Page.Quiz:Header("Eco quiz");if(question>=Questions.Length){T($"Score: {score}/{Questions.Length}");B("Home",()=>Go(Page.Home));break;}T($"{question+1}/{Questions.Length}  {Questions[question]}");if(!answered){B("Yes",()=>Answer(true));B("No",()=>Answer(false));}else{T(feedback);B("Next",()=>{question++;answered=false;});}B("Home",()=>Go(Page.Home));break;
   case Page.About:Header("EcoVision AR 2.0");CityPicker();T("University project • Offline recycling education\nUnity 6 / C# / AR Foundation / ARKit / Unity Inference Engine\nMobileNetV3-Small: Divyansh Shukla (MIT). Four material classes; real-world reliability is limited.\nAlways confirm local collection rules in Morocco or your municipality.");B("Home",()=>Go(Page.Home));break;
  }
  if(error!="")T(error);GUILayout.EndScrollView();GUILayout.EndArea();
 }
 void Answer(bool value){answered=true;bool correct=value==Answers[question];if(correct)score++;feedback=correct?"Correct!":"Not quite. The correct answer is "+(Answers[question]?"yes.":"no.");}
}
}
