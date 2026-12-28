using UnityEngine;

namespace MeltTheDeep.World
{
    // The lift cabin. Stop 0 is the surface and stop n is the bottom of module n.
    // Going down to a module needs the one above complete; going up is always free.
    [DefaultExecutionOrder(-50)] // before PlayerController: first the floor moves, then the player walks on it
    public class Lift : MonoBehaviour
    {
        [SerializeField] PoolProgress progress;
        [SerializeField] CharacterController player;
        [Tooltip("Height of the cabin floor at each stop (world Y), from the surface down")]
        [SerializeField] float[] stops = { 6f, 0f, -6f, -11.5f };
        [Tooltip("Metres per second")]
        [SerializeField, Min(0.1f)] float speed = 3f;
        [Tooltip("Half size of the room inside the cabin (m)")]
        [SerializeField] Vector3 insideHalfSize = new Vector3(1.2f, 1.4f, 1.1f);

        [Header("Shaft")]
        [Tooltip("Closes the door of the cabin, only while it moves")]
        [SerializeField] GameObject gate;
        [Tooltip("Boxes that fill the shaft over and under the cabin: nobody can fall in, or be under it")]
        [SerializeField] Transform fillAbove, fillBelow;
        [Tooltip("From the cabin floor to its roof, and to its underside (m)")]
        [SerializeField] float roof = 2.7f, underside = 0.2f;
        [SerializeField] float shaftTop = 8.7f, shaftBottom = -12f;

        int target;

        public bool IsMoving { get; private set; }
        float FloorY => transform.position.y;

        void Awake()
        {
            if (progress && player && gate && fillAbove && fillBelow) { Settle(); return; }
            Debug.LogError("Lift: assign the progress, the player, the gate and the two boxes in the Inspector.", this);
            enabled = false;
        }

        // The deepest stop it can go to: one more for each complete module, without gaps
        public int DeepestStop
        {
            get
            {
                int stop = 1;
                while (stop < progress.Count && progress.IsComplete(stop)) stop++;
                return stop;
            }
        }

        // The next stop under the cabin. While it goes down, one more: pressing twice goes down two modules
        public int StopBelow
        {
            get
            {
                if (IsMoving && stops[target] < FloorY) return target + 1;
                int stop = 0;
                while (stop < stops.Length && stops[stop] > FloorY - 0.01f) stop++;
                return stop;
            }
        }

        public int StopCount => stops.Length;
        public bool AtSurface => !IsMoving && target == 0;

        public bool PlayerInside
        {
            get
            {
                Vector3 p = transform.InverseTransformPoint(player.transform.position);
                return Mathf.Abs(p.x) < insideHalfSize.x && Mathf.Abs(p.z) < insideHalfSize.z && p.y > -0.5f && p.y < insideHalfSize.y * 2f;
            }
        }

        // The stop closest to a height, to call the cabin from there
        public int NearestStop(float y)
        {
            int best = 0;
            for (int i = 1; i < stops.Length; i++)
                if (Mathf.Abs(stops[i] - y) < Mathf.Abs(stops[best] - y)) best = i;
            return best;
        }

        public void GoTo(int stop)
        {
            target = Mathf.Clamp(stop, 0, DeepestStop);
            IsMoving = true;
        }

        void Update()
        {
            if (!IsMoving) return;
            bool carries = PlayerInside; // before moving: the feet are still on the floor
            Vector3 p = transform.position;
            float y = Mathf.MoveTowards(p.y, stops[target], speed * Time.deltaTime);
            float step = y - p.y;
            transform.position = new Vector3(p.x, y, p.z);
            if (y == stops[target]) IsMoving = false;
            Settle();
            Physics.SyncTransforms(); // or the player would still collide with the old place of the floor
            if (carries) player.Move(Vector3.up * step); // a CharacterController is not moved by the floor
        }

        void Settle()
        {
            gate.SetActive(IsMoving);
            Fill(fillAbove, FloorY + roof, shaftTop);
            Fill(fillBelow, shaftBottom, FloorY - underside);
        }

        // Cubes of 1 m, so the scale is the height
        static void Fill(Transform box, float from, float to)
        {
            box.gameObject.SetActive(to - from > 0.01f);
            Vector3 p = box.position, s = box.localScale;
            box.position = new Vector3(p.x, (from + to) * 0.5f, p.z);
            box.localScale = new Vector3(s.x, Mathf.Max(to - from, 0.01f), s.z);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            foreach (float y in stops)
                Gizmos.DrawWireCube(new Vector3(transform.position.x, y, transform.position.z), new Vector3(insideHalfSize.x, 0f, insideHalfSize.z) * 2f);
        }
    }
}
