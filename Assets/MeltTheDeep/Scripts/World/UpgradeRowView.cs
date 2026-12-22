using TMPro;
using UnityEngine;

namespace MeltTheDeep.World
{
    // How a row looks: one float of the lane rope per level, and a token with the price. It never decides anything.
    public class UpgradeRowView : MonoBehaviour
    {
        [SerializeField] UpgradeRow row;

        [Header("Lane rope")]
        [Tooltip("One per level")]
        [SerializeField] MeshRenderer[] floats;
        [Tooltip("Local X of the first float at each end")]
        [SerializeField] float leftX, rightX;
        [SerializeField, Min(0f)] float spacing = 0.054f;
        [SerializeField, Min(0.01f)] float slideTime = 0.12f;
        [SerializeField] Material pendingMaterial, boughtMaterial;

        [Header("Price token")]
        [SerializeField] Transform token;
        [SerializeField] MeshRenderer tokenRenderer;
        [SerializeField] TMP_Text price;
        [SerializeField] Material affordableMaterial, expensiveMaterial;
        [SerializeField] Color affordableInk = new Color32(18, 50, 74, 255), expensiveInk = new Color32(120, 114, 102, 255);
        [Tooltip("Degrees per second it gets when something is bought")]
        [SerializeField, Min(0f)] float swingPush = 260f;

        float[] speeds;
        float swing, swingSpeed;

        void Awake()
        {
            speeds = new float[floats.Length];
            for (int i = 0; i < floats.Length; i++) SetX(i, TargetX(i));
        }

        void OnEnable()
        {
            row.Bought += OnBought;
            row.Wallet.Changed += RefreshToken;
            RefreshRow();
        }

        void OnDisable()
        {
            row.Bought -= OnBought;
            row.Wallet.Changed -= RefreshToken;
        }

        void OnBought()
        {
            swingSpeed += swingPush;
            RefreshRow();
        }

        void RefreshRow()
        {
            for (int i = 0; i < floats.Length; i++) floats[i].sharedMaterial = i < row.Level ? boughtMaterial : pendingMaterial;
            token.gameObject.SetActive(!row.IsMaxed);
            price.SetText("{0} €", row.Price);
            RefreshToken();
        }

        // The money also changes while the station sells: the token lights up as soon as there is enough
        void RefreshToken()
        {
            Material material = row.CanAfford ? affordableMaterial : expensiveMaterial;
            if (tokenRenderer.sharedMaterial == material) return;
            tokenRenderer.sharedMaterial = material;
            price.color = row.CanAfford ? affordableInk : expensiveInk;
        }

        void Update()
        {
            for (int i = 0; i < floats.Length; i++)
            {
                float x = floats[i].transform.localPosition.x, target = TargetX(i);
                if (x != target) SetX(i, Mathf.Abs(x - target) < 0.0002f ? target : Mathf.SmoothDamp(x, target, ref speeds[i], slideTime));
            }

            if (swing == 0f && swingSpeed == 0f) return;
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f); // a long frame would make the spring explode
            swingSpeed += (-swing * 90f - swingSpeed * 3f) * dt;
            swing += swingSpeed * dt;
            if (Mathf.Abs(swing) < 0.05f && Mathf.Abs(swingSpeed) < 0.5f) swing = swingSpeed = 0f;
            token.localRotation = Quaternion.Euler(0f, 0f, swing);
        }

        // Bought ones wait at the right end, the others at the left. The first to go is the one nearest to the middle
        float TargetX(int i) => i < row.Level ? rightX - i * spacing : leftX + (floats.Length - 1 - i) * spacing;

        void SetX(int i, float x)
        {
            Vector3 p = floats[i].transform.localPosition;
            p.x = x;
            floats[i].transform.localPosition = p;
        }
    }
}
