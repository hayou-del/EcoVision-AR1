using System;
using System.Collections.Generic;
using UnityEngine;
namespace EcoVision {
[Serializable] public class WasteItem {
 public string name, category, status, reason, preparation, collection, mistake, benefit, safety, alternative;
}
[Serializable] public class WasteCatalog { public WasteItem[] items; }
[Serializable] public class ScanRecord { public string date, category, item, status, instructions; public float confidence; }
[Serializable] public class ScanLog { public List<ScanRecord> records = new List<ScanRecord>(); }
public static class RecyclingKnowledge {
 public static WasteCatalog Load() => JsonUtility.FromJson<WasteCatalog>(Resources.Load<TextAsset>("EcoVision/catalog").text);
 public static string Guidance(WasteItem i) => $"Why: {i.reason}\n\n1. {i.preparation}\n2. {i.collection}\n\nAvoid: {i.mistake}\nBenefit: {i.benefit}\nSafety: {i.safety}\nAlternative: {i.alternative}\n\nConfirm acceptance with your local collector; bin colors are illustrative.";
 public static string Status(WasteItem i, bool contaminated, bool accepted) {
  if (i.status == "Special collection required" || i.status == "Non-recyclable" || i.status == "Unknown") return i.status;
  if (i.status == "Compostable where accepted") return i.status;
  if (contaminated || !accepted) return "Conditionally recyclable";
  return i.status == "Compostable where accepted" ? i.status : "Recyclable";
 }
}
}
