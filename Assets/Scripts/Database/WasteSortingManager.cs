
using UnityEngine;

public class WasteSortingManager : MonoBehaviour
{
    public string GetSortingInstructions(WasteCategory category)
    {
        switch (category)
        {
            case WasteCategory.Plastic:
                return "Plastic: Check local recycling rules. Empty and rinse when required.";

            case WasteCategory.Glass:
                return "Glass: Separate glass containers where accepted. Handle broken glass safely.";

            case WasteCategory.Metal:
                return "Metal: Separate accepted metal packaging according to local rules.";

            case WasteCategory.Paper:
                return "Paper: Keep paper clean and dry before recycling.";

            case WasteCategory.Cardboard:
                return "Cardboard: Flatten clean cardboard before recycling.";

            default:
                return "General waste: Check local disposal guidance.";
        }
    }
}
