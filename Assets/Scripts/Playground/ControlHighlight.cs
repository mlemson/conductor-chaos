// Conductor Chaos — de hendel of knop waar je hand op wijst licht op (warme rand en iets feller), zodat je ziet wat je
// kunt bedienen. Het oplichten is lokale presentatie; de server gebruikt dezelfde mikregel (Aimed), zodat klikken
// precies de opgelichte cabinehendel pakt of startknop indrukt. Camera en input blijven ongemoeid.
// Alleen bedieningen die echt iets doen lichten op; knoppen zonder functie blijven gewoon.
using UnityEngine;

namespace ConductorChaos.Playground
{
    internal sealed class ControlHighlight : MonoBehaviour
    {
        // Armbereik rond de lessenaar (wat oplicht, kun je ook aanklikken); ruime straal zodat een knop net naast je mikpunt telt.
        const float Reach = 1.5f, Radius = .13f;
        static readonly int Rim = Shader.PropertyToID("_Rim"), RimColor = Shader.PropertyToID("_RimColor"),
            RampShift = Shader.PropertyToID("_RampShift");
        static readonly Color Glow = new(1f, .93f, .63f); // ChaosUI.GoldLight

        readonly RaycastHit[] hits = new RaycastHit[24];
        MaterialPropertyBlock block;
        Renderer[] lit = System.Array.Empty<Renderer>();
        Transform current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var go = new GameObject("Bedieningsoplichter");
            DontDestroyOnLoad(go);
            go.AddComponent<ControlHighlight>();
        }

        /// <summary>De werkende hendel of knop bij dit vlak (het vlak zelf of een ouder), anders null.</summary>
        internal static Transform FindControl(Transform node)
        {
            for (int depth = 0; node && depth < 3; depth++, node = node.parent)
                if (node.name is "Cabinehendel fysica" or "ThrottleLever" or "Regulator" or "Button_Start" or "StartButton"
                    or "Button_Stop" or "Switch_Lever" or "Wissel" or "Col_Lever_Slew" or "Col_Lever_Hoist")
                    return node;
            return null;
        }

        /// <summary>De werkende bediening waar deze speler met de armen op mikt, anders null. Draait ook op de server:
        /// een klik pakt of drukt precies wat hier oplicht (TrainDrive, PlaygroundPlayer).</summary>
        internal static Transform Aimed(PlaygroundPlayer player, RaycastHit[] buffer)
        {
            if (!player || !player.LeftArm || !player.RightArm) return null;
            Vector3 origin = (player.LeftArm.position + player.RightArm.position) * .5f;
            int count = Physics.SphereCastNonAlloc(origin, Radius, player.CabAimForward, buffer, Reach, ~0, QueryTriggerInteraction.Ignore);
            Transform target = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = buffer[i];
                if (hit.distance >= nearest || hit.collider.transform.IsChildOf(player.transform)) continue;
                var control = FindControl(hit.collider.transform);
                if (!control) continue;
                target = control;
                nearest = hit.distance;
            }
            return target;
        }

        void Update()
        {
            PlaygroundPlayer player = null;
            foreach (var candidate in PlaygroundPlayer.SpawnedPlayers)
                if (candidate && candidate.IsSpawned && candidate.IsOwner) { player = candidate; break; }
            Transform target = Aimed(player, hits);
            if (target != current)
            {
                Apply(false);
                current = target;
                lit = target ? target.GetComponentsInChildren<Renderer>() : System.Array.Empty<Renderer>();
            }
            // Elke frame opnieuw: TrainDrive zet bij aan/uit zijn eigen blok op de startknop terug.
            Apply(true);
        }

        void OnDisable() => Apply(false);

        // Werkt via het bestaande propertyblok, zodat andere waarden (zoals het brandende startknopje) blijven staan.
        void Apply(bool on)
        {
            block ??= new MaterialPropertyBlock();
            // Zacht pulserend, zodat het oplichten niet verward wordt met een knop die "aan" staat.
            float pulse = .75f + .25f * Mathf.Sin(Time.unscaledTime * 7f);
            foreach (var renderer in lit)
            {
                if (!renderer) continue;
                var material = renderer.sharedMaterial;
                if (!material || !material.HasProperty(Rim)) continue;
                renderer.GetPropertyBlock(block);
                block.SetFloat(Rim, on ? 2.4f * pulse : material.GetFloat(Rim));
                block.SetColor(RimColor, on ? Glow : material.GetColor(RimColor));
                block.SetFloat(RampShift, material.GetFloat(RampShift) + (on ? .5f * pulse : 0f));
                renderer.SetPropertyBlock(block);
            }
        }
    }
}
