using ConductorChaos.Playground;
using UnityEngine;
using UnityEngine.UI;

namespace ConductorChaos.UI
{
    // Local bar under the view centre: how hard the item in your hand will be thrown.
    internal sealed class ThrowMeter : MonoBehaviour
    {
        private PlaygroundPlayer player;
        private Canvas canvas;
        private RectTransform fill;
        private Image tint;
        private float shown;

        private void Start()
        {
            player = GetComponent<PlaygroundPlayer>();
            canvas = ChaosUI.MakeCanvas(null, "Throw meter", false);
            RectTransform bar = ChaosUI.Panel(canvas.transform, "Bar", new Vector2(.45f, .30f), new Vector2(.55f, .325f), ChaosUI.Slate, 2, ChaosUI.Dark);
            RectTransform track = ChaosUI.Rect(bar, "Track", Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            fill = ChaosUI.Panel(track, "Power", Vector2.zero, Vector2.one, ChaosUI.Gold);
            tint = fill.GetComponent<Image>();
            canvas.enabled = false;
        }

        private void LateUpdate()
        {
            float charge = player.IsSpawned ? player.ThrowCharge : 0f;
            shown = charge > 0f ? Mathf.MoveTowards(shown, charge, 2.5f * Time.unscaledDeltaTime) : 0f;
            canvas.enabled = shown > 0f && !PlaygroundMenu.BlocksInput;
            if (!canvas.enabled) return;
            fill.anchorMax = new Vector2(shown, 1f);
            tint.color = Color.Lerp(ChaosUI.Gold, ChaosUI.TrainRed, Mathf.InverseLerp(.6f, 1f, shown));
        }

        private void OnDestroy()
        {
            if (canvas) Destroy(canvas.gameObject);
        }
    }
}
