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
 GUIStyle title, body, button, card, small, secondary, badgeStyle, navStyle;
 Texture2D hero, binArt, darkCard, lightCard, primaryDark, primaryLight;
 static readonly Color Forest=new Color(.063f,.184f,.145f), Lime=new Color(.73f,.91f,.54f), Paper=new Color(.94f,.96f,.91f), Ink=new Color(.08f,.23f,.17f);
 GUIStyle toggleStyle;
 bool Light => page==Page.Result||page==Page.Guide||page==Page.History||page==Page.Confirm;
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
 Texture2D Illustration(bool isBin){
  const int w=240,h=200;var t=new Texture2D(w,h,TextureFormat.RGBA32,false);
  var clear=new Color(0,0,0,0);
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
   float u=(x-120)/100f,v=(y-100)/100f;Color c=clear;
   if(isBin){
    if(u*u/.77f+Mathf.Pow((v+.77f)/.15f,2)<1)c=new Color(.14f,.26f,.18f,.15f);
    if(v>-.65f&&v<.48f&&Mathf.Abs(u)<.40f+.09f*v)c=Color.Lerp(new Color(.10f,.43f,.27f),new Color(.35f,.65f,.35f),(u+.5f));
    if(v>.44f&&v<.59f&&Mathf.Abs(u)<.53f)c=new Color(.12f,.33f,.21f);
    if(v>.59f&&v<.68f&&Mathf.Abs(u)<.17f)c=new Color(.13f,.38f,.22f);
    if(Mathf.Abs(v+.12f)<.045f&&Mathf.Abs(u)<.22f)c=Paper;
    if(Mathf.Abs(v+.23f)<.025f&&Mathf.Abs(u)<.14f)c=Paper;
   }else{
    float d=u*u+v*v;
    if(d<.72f){c=Color.Lerp(new Color(.20f,.49f,.43f),new Color(.49f,.78f,.62f),Mathf.Clamp01((u+v+1.5f)/3f));
     if(Mathf.Sin(u*9f+Mathf.Sin(v*8f)*1.5f)+Mathf.Cos(v*11f-u*3f)>.45f)c=Lime;}
    float a=(u+.64f)*.7f+(v+.42f)*.7f,b=(v+.42f)*.7f-(u+.64f)*.7f;
    if(a*a/.16f+b*b/.035f<1)c=new Color(.42f,.72f,.38f);
    a=(u-.73f)*.7f-(v-.42f)*.7f;b=(v-.42f)*.7f+(u-.73f)*.7f;
    if(a*a/.18f+b*b/.045f<1)c=Lime;
   }
   t.SetPixel(x,y,c);
  }t.Apply();return t;
 }
 void Art(Texture2D tex,float height){var area=GUILayoutUtility.GetRect(1,height,GUILayout.ExpandWidth(true));GUI.DrawTexture(area,tex,ScaleMode.ScaleToFit,true);}
 void Styles(){
  title=new GUIStyle(GUI.skin.label){fontSize=36,fontStyle=FontStyle.Bold,wordWrap=true};
  body=new GUIStyle(GUI.skin.label){fontSize=19,wordWrap=true};
  small=new GUIStyle(body){fontSize=15,fontStyle=FontStyle.Bold};
  button=new GUIStyle(GUI.skin.button){fontSize=20,fontStyle=FontStyle.Bold,wordWrap=true,padding=new RectOffset(15,15,12,12),border=new RectOffset(14,14,14,14)};
  card=new GUIStyle(GUI.skin.box){padding=new RectOffset(20,20,18,18),border=new RectOffset(14,14,14,14)};
  toggleStyle=new GUIStyle(GUI.skin.toggle){fontSize=17,wordWrap=true};secondary=new GUIStyle(button);navStyle=new GUIStyle(button){fontSize=13,padding=new RectOffset(4,4,8,8)};
  badgeStyle=new GUIStyle(body){fontSize=16,fontStyle=FontStyle.Bold,padding=new RectOffset(12,12,7,7),border=new RectOffset(14,14,14,14)};
  darkCard=Rounded(new Color(.11f,.27f,.21f));lightCard=Rounded(Color.white);primaryDark=Rounded(Lime);primaryLight=Rounded(new Color(.10f,.40f,.27f));
  badgeStyle.normal.background=Rounded(new Color(.97f,.86f,.55f));badgeStyle.normal.textColor=new Color(.28f,.19f,.04f);
  hero=Illustration(false);binArt=Illustration(true);
 }
 void Theme(){
  title.normal.textColor=Light?Ink:Color.white;body.normal.textColor=Light?Ink:new Color(.85f,.92f,.87f);small.normal.textColor=Light?new Color(.25f,.45f,.34f):Lime;
  card.normal.background=Light?lightCard:darkCard;toggleStyle.normal.textColor=toggleStyle.onNormal.textColor=toggleStyle.hover.textColor=toggleStyle.onHover.textColor=Light?Ink:Color.white;
  button.normal.background=button.hover.background=button.active.background=Light?primaryLight:primaryDark;
  button.normal.textColor=button.hover.textColor=button.active.textColor=Light?Color.white:Ink;
  secondary.normal.background=secondary.hover.background=secondary.active.background=Light?lightCard:darkCard;
  secondary.normal.textColor=secondary.hover.textColor=secondary.active.textColor=Light?Ink:Color.white;
  navStyle.normal.background=navStyle.hover.background=navStyle.active.background=darkCard;
  navStyle.normal.textColor=navStyle.hover.textColor=navStyle.active.textColor=Lime;
 }
 void B(string text,Action action){GUILayout.Space(7);if(GUILayout.Button(text,button,GUILayout.MinHeight(54)))action();}
 void S(string text,Action action){GUILayout.Space(5);if(GUILayout.Button(text,secondary,GUILayout.MinHeight(46)))action();}
 void T(string text)=>GUILayout.Label(text,body);
 void Header(string text){GUILayout.Label("E C O V I S I O N   /   A R",small);GUILayout.Space(6);GUILayout.Label(text,title);GUILayout.Space(12);}
 void Nav(){GUILayout.BeginHorizontal();if(GUILayout.Button("Accueil",navStyle,GUILayout.Height(44)))Go(Page.Home);if(GUILayout.Button("Guide",navStyle,GUILayout.Height(44))){query="";Go(Page.Guide);}if(GUILayout.Button("Historique",navStyle,GUILayout.Height(44)))Go(Page.History);GUILayout.EndHorizontal();}
 static string MaterialName(string value)=>value switch {"Plastic"=>"Plastique","Metal"=>"Métal","Glass"=>"Verre","Organic"=>"Organique","Paper"=>"Papier","Cardboard"=>"Carton","Special"=>"Spécial","Mixed"=>"Mixte","Residual"=>"Résiduel",_=>"Inconnu"};
 static string ItemName(string value)=>value switch {"Plastic bottle"=>"Bouteille en plastique","Plastic bag"=>"Sac plastique","Plastic food tray"=>"Barquette plastique","Yogurt cup"=>"Pot de yaourt","Styrofoam"=>"Polystyrène","Plastic sachet"=>"Sachet plastique","Office paper"=>"Papier de bureau","Newspaper"=>"Journal","Receipt"=>"Ticket de caisse","Tissue"=>"Mouchoir","Cardboard box"=>"Boîte en carton","Greasy pizza box"=>"Carton de pizza gras","Egg carton"=>"Boîte à œufs","Glass bottle"=>"Bouteille en verre","Glass jar"=>"Bocal en verre","Broken glass"=>"Verre cassé","Mirror"=>"Miroir","Ceramic plate"=>"Assiette en céramique","Aluminum can"=>"Canette aluminium","Steel food can"=>"Boîte de conserve","Aluminum foil"=>"Papier aluminium","Aerosol can"=>"Aérosol","Fruit peel"=>"Épluchure de fruit","Vegetable scraps"=>"Restes de légumes","Meat leftovers"=>"Restes de viande","Coffee grounds"=>"Marc de café","AA battery"=>"Pile AA","Lithium battery"=>"Batterie lithium","Old phone"=>"Ancien téléphone","Cable"=>"Câble","Milk carton"=>"Brique de lait","Chip packet"=>"Sachet de chips","Disposable diaper"=>"Couche jetable","Expired medicine"=>"Médicament périmé","Paint container"=>"Pot de peinture","Unknown object"=>"Objet inconnu",_=>value};
 static string StatusName(string value)=>value switch {"Recyclable"=>"Recyclable","Conditionally recyclable"=>"Sous conditions","Non-recyclable"=>"Non recyclable","Compostable where accepted"=>"Compostable si accepté","Special collection required"=>"Collecte spéciale","Unknown"=>"Inconnu",_=>value};
 void OnGUI(){
  if(title==null)Styles(); Theme();
  float scale=Math.Min(Screen.width/440f,Screen.height/750f);GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(scale,scale,1));
  var safe=Screen.safeArea;var r=new Rect(safe.x/scale,(Screen.height-safe.yMax)/scale,safe.width/scale,safe.height/scale);
  bool live=page==Page.Scan||page==Page.AR;
  if(!live){GUI.color=Light?Paper:Forest;GUI.DrawTexture(new Rect(0,0,Screen.width/scale,Screen.height/scale),Texture2D.whiteTexture);GUI.color=Color.white;}
  GUILayout.BeginArea(new Rect(r.x+12,r.y+8,r.width-24,r.height-16));
  if(live){GUILayout.BeginVertical(card);Header(page==Page.Scan?"Scanner":"Trier en AR");T(page==Page.Scan?"Centrez votre objet dans le cadre.":"Déplacez lentement le téléphone, puis touchez une surface horizontale.");GUILayout.EndVertical();GUILayout.FlexibleSpace();
    if(page==Page.Scan){DrawFrame(new Rect((r.width-24)*.12f,r.height*.25f,(r.width-24)*.76f,r.height*.33f));}
    GUILayout.BeginVertical(card);
    if(page==Page.Scan){if(busy)T("Analyse en cours…");else if(permissionPending)T("Autorisation de la caméra…");else B("Scanner maintenant",()=>StartCoroutine(Scan()));S("Choisir manuellement (sans IA)",()=>{category="Unknown";confidence=-1;Go(Page.Confirm);});}
    else{T("Bac pédagogique — ne représente pas un bac local réel.");T(selected.category+" • "+selected.collection);T("Tracking: "+ARSession.state);B("Replacer le bac",()=>{if(bin!=null)Destroy(bin);bin=null;});S("Consignes sans AR",()=>Go(Page.Result));}
    if(error!="")T(error);S("Retour",()=>Go(page==Page.AR?Page.Result:Page.Home));GUILayout.EndVertical();GUILayout.EndArea();return;
  }
  scroll=GUILayout.BeginScrollView(scroll);
  switch(page){
   case Page.Splash:Header("Un geste pour demain.");Art(hero,245);T("Chargement du guide hors ligne…");break;
   case Page.Home:
    Header("Un geste pour demain.");
    GUILayout.Label("MAROC  /  "+city.ToUpperInvariant(),small);
    Art(hero,245);
    T("Scannez un déchet. Découvrez comment le trier et protégez votre environnement.");
    B("Scanner",StartScan);GUILayout.Space(12);
    GUILayout.BeginVertical(card);GUILayout.Label("APPRENDRE ET AGIR",small);
    S("Guide du recyclage",()=>{query="";Go(Page.Guide);});S("Quiz écologique",()=>{question=score=0;answered=false;feedback="";Go(Page.Quiz);});S("Ville et à propos",()=>Go(Page.About));GUILayout.EndVertical();
    GUILayout.Space(12);Nav();break;
   case Page.Confirm:Header("Confirmer le déchet");T(confidence<0?"Sélection manuelle — sans IA":$"IA : {MaterialName(category)} • {confidence:P0}. Matériau estimé, pas identité de l’objet.");T("Confirmez le déchet. L’IA reconnaît uniquement le métal, le plastique, le verre et les matières organiques. Elle peut se tromper.");T("Recherchez un déchet ou affichez tous les matériaux.");query=GUILayout.TextField(query,GUILayout.Height(40));S("Afficher tous les matériaux",()=>{showAll=true;query="";});foreach(var item in catalog.items.Where(i=>(query.Length==0?showAll||category=="Unknown"||i.category==category||i.category=="Special":(i.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||ItemName(i.name).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))))B(ItemName(item.name),()=>Choose(item));S("Scanner à nouveau",StartScan);break;
   case Page.Result:
   GUILayout.Label("RÉSULTAT",small);Art(binArt,150);Header(MaterialName(selected.category));T(ItemName(selected.name));
   GUILayout.Label(StatusName(RecyclingKnowledge.Status(selected,contaminated,accepted)),badgeStyle);
   T(confidence<0?"Sélection manuelle":$"IA : {MaterialName(category)} • {confidence:P0}");if(saved)T("Saved. Rescan to create a new history entry.");T("1 / L’objet contient-il des restes ou des saletés ?");
   bool dirty=GUILayout.Toggle(contaminated," Oui, il reste des saletés ou aliments",toggleStyle);if(dirty!=contaminated)saved=false;contaminated=dirty;int oldChoice=collectionChoice;
   T("2 / Une collecte séparée est-elle disponible à "+city+" ?");
   if(GUILayout.Toggle(collectionChoice==0," Je ne sais pas",toggleStyle))collectionChoice=0;
   if(GUILayout.Toggle(collectionChoice==1," Oui, ce déchet est accepté",toggleStyle))collectionChoice=1;
   if(GUILayout.Toggle(collectionChoice==2," Non, aucune collecte séparée",toggleStyle))collectionChoice=2;
   accepted=collectionChoice==1;if(oldChoice!=collectionChoice)saved=false;GUILayout.BeginVertical(card);GUILayout.Label("COMMENT TRIER ?",small);T("1. "+selected.preparation);T("2. "+selected.collection);T("3. Vérifier la collecte locale.");T(RecyclingKnowledge.Guidance(selected));T(LocalRoute());GUILayout.EndVertical();B("Voir en AR",()=>Go(Page.AR));S(saved?"Enregistré":"Enregistrer",Save);S("Scanner à nouveau",StartScan);S("Accueil",()=>Go(Page.Home));break;
   case Page.Guide:Header("Guide du recyclage");query=GUILayout.TextField(query,GUILayout.Height(40));foreach(var item in catalog.items.Where(i=>(i.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||ItemName(i.name).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)||i.category.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))B(ItemName(item.name)+" / "+MaterialName(item.category),()=>{category="Unknown";confidence=-1;Choose(item);});S("Accueil",()=>Go(Page.Home));break;
   case Page.History:Header("Historique");if(log.records.Count==0)T("No saved scans yet.");foreach(var record in log.records){GUILayout.BeginVertical(card);T(record.date+"  •  "+record.item);T(record.status+" / "+record.category);T(record.instructions);GUILayout.EndVertical();}B("Clear history",()=>{if(error=="Tap Clear history again to confirm."){log.records.Clear();Persist();error="History cleared.";}else error="Tap Clear history again to confirm.";});S("Accueil",()=>Go(Page.Home));break;
   case Page.Quiz:Header("Quiz écologique");if(question>=Questions.Length){T($"Score: {score}/{Questions.Length}");S("Accueil",()=>Go(Page.Home));break;}T($"{question+1}/{Questions.Length}  {Questions[question]}");if(!answered){B("Yes",()=>Answer(true));B("No",()=>Answer(false));}else{T(feedback);B("Next",()=>{question++;answered=false;});}S("Accueil",()=>Go(Page.Home));break;
   case Page.About:Header("EcoVision AR 2.0");CityPicker();T("University project • Offline recycling education\nUnity 6 / C# / AR Foundation / ARKit / Unity Inference Engine\nMobileNetV3-Small: Divyansh Shukla (MIT). Four material classes; real-world reliability is limited.\nAlways confirm local collection rules in Morocco or your municipality.");S("Accueil",()=>Go(Page.Home));break;
  }
  if(error!="")T(error);GUILayout.EndScrollView();GUILayout.EndArea();
 }
 void Answer(bool value){answered=true;bool correct=value==Answers[question];if(correct)score++;feedback=correct?"Correct!":"Not quite. The correct answer is "+(Answers[question]?"yes.":"no.");}
}
}
