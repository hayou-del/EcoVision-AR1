
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using System.Collections.Generic;

public class ARBinPlacement : MonoBehaviour
{
    [SerializeField] private GameObject binPrefab;

    private ARRaycastManager raycastManager;
    private GameObject spawnedBin;

    private static readonly List<ARRaycastHit> hits =
        new List<ARRaycastHit>();

    void Awake()
    {
        raycastManager = GetComponent<ARRaycastManager>();
    }

    void Update()
    {
        if (Input.touchCount == 0)
            return;

        Touch touch = Input.GetTouch(0);

        if (touch.phase != TouchPhase.Began)
            return;

        if (raycastManager.Raycast(
            touch.position,
            hits,
            TrackableType.PlaneWithinPolygon))
        {
            Pose hitPose = hits[0].pose;

            if (spawnedBin == null)
            {
                spawnedBin = Instantiate(
                    binPrefab,
                    hitPose.position,
                    hitPose.rotation
                );
            }
            else
            {
                spawnedBin.transform.SetPositionAndRotation(
                    hitPose.position,
                    hitPose.rotation
                );
            }
        }
    }
}
