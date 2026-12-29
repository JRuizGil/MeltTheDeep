using MeltTheDeep.Ice;
using UnityEngine;

namespace MeltTheDeep.World
{
    // A heater left on the ice. It gets hot, melts a ball of ice around the place where it was put, and goes out.
    // The melted ice turns into steam: it opens the way and counts for the module, but there is no water to sell.
    public class Heater : MonoBehaviour
    {
        [Tooltip("Of the ball of ice it melts (m). The player is 1.8 m tall")]
        [SerializeField, Min(0.5f)] float radius = 1.4f;
        [Tooltip("Seconds until the ice starts to melt: time to step back")]
        [SerializeField, Min(0f)] float warmUp = 0.8f;
        [Tooltip("Seconds the ball takes to reach its full size")]
        [SerializeField, Min(0.1f)] float meltTime = 1.6f;

        [Header("Parts")]
        [SerializeField] MeshRenderer coil;
        [SerializeField] Light glow;
        [SerializeField] ParticleSystem steam;
        [SerializeField] AudioSource clank, hiss;
        [SerializeField, ColorUsage(false, true)] Color hotColor = new Color(2f, 0.42f, 0.05f);

        [Header("Fall")]
        [Tooltip("What holds it: ice, rock and the pool")]
        [SerializeField] LayerMask ground;
        [Tooltip("From its centre to the end of the coil (m)")]
        [SerializeField, Min(0f)] float foot = 0.3f;

        const float Tick = 0.1f;    // seconds. Each melt rebuilds many pieces of ice: not in every frame
        const float Power = 100f;   // density lost in one tick: enough to leave even the hardest ice clean
        const float CoolTime = 2f;  // seconds the coil takes to go dark
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        IceVolume ice;
        PoolProgress progress;
        Vector3 center;             // of the ball. It stays there when the heater falls
        float age, nextTick, fallSpeed, glowStart;
        bool done;

        // While it works, another one here would melt the same ice
        public bool IsWorkingOn(Vector3 point) => !done && Vector3.Distance(center, point) < radius;

        // The tool calls it just after creating the heater
        public void Place(IceVolume where, PoolProgress counter)
        {
            ice = where;
            progress = counter;
            center = transform.position;
            nextTick = warmUp;
            glowStart = glow.intensity;
            coil.material.EnableKeyword("_EMISSION"); // .material makes a copy: each heater has its own heat
            clank.Play();
            hiss.Play();
        }

        void Update()
        {
            age += Time.deltaTime;
            float end = warmUp + meltTime;
            float heat = Mathf.Min(Mathf.Clamp01(age / warmUp), 1f - Mathf.Clamp01((age - end) / CoolTime));
            coil.material.SetColor(Emission, hotColor * heat);
            glow.intensity = glowStart * heat;
            hiss.volume = 0.6f * heat;

            if (!done && age >= nextTick) MeltStep((age - warmUp) / meltTime);
            if (done) Fall(); // not before: with ice around its centre the ray would start inside and find no floor
            if (age < end + CoolTime) return;
            hiss.Stop();
            glow.enabled = false;
        }

        // 'part' goes from 0 to 1 while the ball grows
        void MeltStep(float part)
        {
            nextTick += Tick;
            done = part >= 1f;
            float size = radius * Mathf.Clamp01(part);
            // Half a metre up, like the HUD: on the floor of a module it counts for that module, not for the next one
            progress.AddLitres(center + Vector3.up * 0.5f, ice.DensityToLitres(ice.Melt(center, size, Power)));
            for (int i = 0; i < 8; i++)
                steam.Emit(new ParticleSystem.EmitParams { position = center + Random.insideUnitSphere * size, velocity = Vector3.up * 1.2f }, 1);
        }

        // Without ice under it, it drops to the bottom of its own hole, and stands up on the way
        void Fall()
        {
            fallSpeed += 9.81f * Time.deltaTime;
            float step = fallSpeed * Time.deltaTime;
            if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, foot + step, ground, QueryTriggerInteraction.Ignore))
            {
                step = Mathf.Max(hit.distance - foot, 0f);
                fallSpeed = 0f;
            }
            transform.position += Vector3.down * step;
            Quaternion upright = Quaternion.FromToRotation(transform.up, Vector3.up) * transform.rotation;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, upright, 270f * Time.deltaTime);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(Application.isPlaying ? center : transform.position, radius);
        }
    }
}
