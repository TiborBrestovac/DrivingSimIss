using UnityEngine;
using DrivingSim;

public class CarSpawner : MonoBehaviour
{
    public RoadPath roadPath;
    public GameObject playerCar;
    public float heightOffset = 0.5f;

    void Start()
    {
        SpawnRandomCar();
    }

    public GameObject SpawnRandomCar()
    {
        if (roadPath == null || roadPath.Count < 2)
        {
            Debug.LogWarning("RoadPath is missing or has too few points.");
            return null;
        }

        if (playerCar == null)
        {
            Debug.LogWarning("PlayerCar is not assigned.");
            return null;
        }

        float randomS = Random.Range(0f, roadPath.Length);

        bool rightLane = Random.value > 0.5f;
        float lateralOffset =
            (rightLane ? 1f : -1f) * (roadPath.laneWidth * 0.5f);

        Vector3 spawnPos = roadPath.GetLanePoint(randomS, lateralOffset);
        spawnPos.y += heightOffset;

        Vector3 forward = roadPath.GetTangent(randomS);

        if (!rightLane)
        {
            forward = -forward;
        }

        Quaternion spawnRot = Quaternion.LookRotation(forward, Vector3.up);

        playerCar.transform.SetPositionAndRotation(spawnPos, spawnRot);

        return playerCar;
    }
}