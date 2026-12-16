using UnityEngine;
using DrivingSim;

public class CarSpawner : MonoBehaviour
{
    public RoadPath roadPath;
    public GameObject carPrefab;
    public float heightOffset = 0.5f; // Half the car's height so wheels sit on the road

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

        // 1. Pick a random distance along the total road length
        float randomS = Random.Range(0f, roadPath.Length);

        // 2. Pick a lane (positive = right lane, negative = left lane)
        bool rightLane = Random.value > 0.5f;
        float lateralOffset = (rightLane ? 1f : -1f) * (roadPath.laneWidth * 0.5f);

        // 3. Get the world position and slightly raise Y so it doesn't clip into the asphalt
        Vector3 spawnPos = roadPath.GetLanePoint(randomS, lateralOffset);
        spawnPos.y += heightOffset;

        // 4. Get the road's forward direction (flip it if driving in the opposite lane)
        Vector3 forward = roadPath.GetTangent(randomS);
        if (!rightLane) 
        {
            forward = -forward; // Remove this block if both lanes are one-way
        }

        Quaternion spawnRot = Quaternion.LookRotation(forward, Vector3.up);

        // 5. Instantiate the car
        return Instantiate(carPrefab, spawnPos, spawnRot);
    }
}