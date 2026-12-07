using System;
using UnityEngine;
using Unity.InferenceEngine;
namespace EcoVision {
public sealed class WasteInference : IDisposable {
 public static readonly string[] Labels = {"Metal","Plastic","Glass","Organic"};
 Worker worker;
 public WasteInference() {
  var asset = Resources.Load<ModelAsset>("EcoVision/waste_classifier");
  if (!asset) throw new InvalidOperationException("Classifier asset not imported.");
  worker = new Worker(ModelLoader.Load(asset), BackendType.CPU);
 }
 public (string category,float confidence) Predict(Texture2D image) {
  const int n=224;
  var data=new float[3*n*n];
  for(int y=0;y<n;y++) for(int x=0;x<n;x++) {
   var p=image.GetPixelBilinear((x+.5f)/n,1-(y+.5f)/n);
   int j=y*n+x; data[j]=(p.r-.485f)/.229f; data[j+n*n]=(p.g-.456f)/.224f; data[j+2*n*n]=(p.b-.406f)/.225f;
  }
  using var input=new Tensor<float>(new TensorShape(1,3,n,n),data);
  worker.Schedule(input);
  using var output=((Tensor<float>)worker.PeekOutput()).ReadbackAndClone();
  var values=output.DownloadToArray();
  if(values.Length!=Labels.Length) throw new InvalidOperationException("Unexpected classifier output.");
  int best=0; for(int i=1;i<values.Length;i++) if(values[i]>values[best])best=i;
  double sum=0; foreach(float v in values) { if(float.IsNaN(v)||float.IsInfinity(v)) throw new InvalidOperationException("Invalid model output."); sum+=Math.Exp(v-values[best]); }
  float confidence=(float)(1/sum);
  return (confidence>=.70f?Labels[best]:"Unknown",confidence);
 }
 public void Dispose(){worker?.Dispose();}
}
}
