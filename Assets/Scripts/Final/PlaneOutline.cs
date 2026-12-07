using UnityEngine;
using UnityEngine.XR.ARFoundation;
namespace EcoVision {
public class PlaneOutline : MonoBehaviour {
 ARPlane plane; LineRenderer line; Material material;
 void Awake(){
  plane=GetComponent<ARPlane>();line=gameObject.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.widthMultiplier=.008f;
  var shader=Shader.Find("Sprites/Default");if(shader!=null){material=new Material(shader);line.sharedMaterial=material;}
  line.startColor=line.endColor=new Color(.2f,.9f,.55f);
 }
 void Update(){var b=plane.boundary;line.positionCount=b.Length;for(int i=0;i<b.Length;i++)line.SetPosition(i,new Vector3(b[i].x,.005f,b[i].y));}
 void OnDestroy(){if(material!=null)Destroy(material);}
}
}
