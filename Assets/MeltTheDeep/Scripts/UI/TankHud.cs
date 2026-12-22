using MeltTheDeep.Water;
using TMPro;
using UnityEngine;

namespace MeltTheDeep.UI
{
    // Joins the tank with what is on screen. The tank does not know the HUD exists.
    public class TankHud : MonoBehaviour
    {
        [SerializeField] WaterTank tank;
        [Tooltip("Its turns move the water of the gauge")]
        [SerializeField] Transform view;

        [Header("Parts")]
        [SerializeField] TankGauge gauge;
        [Tooltip("Goes up and down with the water")]
        [SerializeField] HudTag marker;
        [SerializeField] TMP_Text reading;
        [Tooltip("Numbers of the scale, from bottom to top")]
        [SerializeField] TMP_Text[] scale;
        [Tooltip("Only when the tank is full: how to empty it")]
        [SerializeField] GameObject emptyHint;

        [Header("Colours")]
        [SerializeField] Color tagColor = new Color32(243, 234, 211, 255), fullColor = new Color32(222, 66, 50, 255);
        [SerializeField] Color inkColor = new Color32(10, 30, 46, 255);

        int shownLitres = -1;
        bool shownFull;
        float lastYaw;

        void Awake()
        {
            if (tank && view && gauge && marker && reading && emptyHint) return;
            Debug.LogError("TankHud: assign the tank, the view and all the parts in the Inspector.", this);
            enabled = false;
        }

        void OnEnable()
        {
            if (!tank || !gauge) return;
            tank.Changed += OnTankChanged;
            gauge.SetLevel(tank.Fraction, true); // the event only tells changes: the first value is asked for
            for (int i = 0; i < scale.Length; i++) scale[i].SetText("{0}", tank.Capacity * (i + 1) / (scale.Length + 1));
            lastYaw = view.eulerAngles.y;
            shownLitres = -1;
            ShowFull(false);
        }

        void OnDisable()
        {
            if (tank) tank.Changed -= OnTankChanged;
        }

        void OnTankChanged() => gauge.SetLevel(tank.Fraction);

        void LateUpdate()
        {
            float dt = Time.deltaTime, yaw = view.eulerAngles.y;
            gauge.Move(dt > 0f ? Mathf.DeltaAngle(lastYaw, yaw) / dt : 0f, dt);
            lastYaw = yaw;

            RectTransform t = marker.rectTransform;
            t.anchoredPosition = new Vector2(t.anchoredPosition.x, gauge.SurfaceY);

            // A new text rebuilds its mesh: only when the number changes
            int litres = Mathf.FloorToInt(gauge.Level * tank.Capacity + 0.01f);
            if (litres != shownLitres)
            {
                shownLitres = litres;
                reading.SetText("{0} L", litres);
            }
            if (gauge.IsFull != shownFull) ShowFull(gauge.IsFull);
        }

        void ShowFull(bool full)
        {
            shownFull = full;
            marker.color = full ? fullColor : tagColor;
            reading.color = full ? tagColor : inkColor;
            emptyHint.SetActive(full);
        }
    }
}
