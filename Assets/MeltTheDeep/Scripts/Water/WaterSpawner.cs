using MeltTheDeep.Tools;
using UnityEngine;

namespace MeltTheDeep.Water
{
    // Turns the litres melted by the jet into water balls.
    public class WaterSpawner : MonoBehaviour
    {
        [SerializeField] JetTool jetTool;
        [SerializeField] WaterBallPool pool;

        [Header("Balls")]
        [SerializeField, Min(0.1f)] float litresPerBall = 20f;
        [Tooltip("Limit per melt event, so one frame never creates too many")]
        [SerializeField, Min(1)] int maxBallsPerMelt = 4;

        [Header("Position")]
        [Tooltip("Gap between the ice and the new ball, towards the camera")]
        [SerializeField, Min(0f)] float spawnGap = 0.1f;
        [Tooltip("Random shift. Smaller than the gap, or balls could appear inside the ice")]
        [SerializeField, Min(0f)] float spawnJitter = 0.08f;

        float storedLitres; // melted water that is not a ball yet

        void OnEnable()  { if (jetTool) jetTool.Melted += AddLitres; }
        void OnDisable() { if (jetTool) jetTool.Melted -= AddLitres; }

        void AddLitres(Vector3 point, Vector3 normal, float litres)
        {
            storedLitres += litres;

            // Back along the jet, not along the normal: the ray came through there, so it is free.
            // In a narrow hole the normal points at the opposite wall and the balls got stuck in it
            Vector3 toCamera = (jetTool.PlayerCamera.transform.position - point).normalized;
            float distance = WaterBall.RadiusFromLitres(litresPerBall) + spawnGap;

            for (int i = 0; i < maxBallsPerMelt && storedLitres >= litresPerBall; i++)
            {
                Vector3 position = point + toCamera * distance + Random.insideUnitSphere * spawnJitter;
                if (!pool.TrySpawn(position, 0, litresPerBall))
                {
                    // Pool full: keep one ball at most, or a burst would come out when there is room
                    storedLitres = litresPerBall;
                    return;
                }
                storedLitres -= litresPerBall;
            }
        }

        void OnValidate() => spawnJitter = Mathf.Min(spawnJitter, spawnGap);
    }
}
