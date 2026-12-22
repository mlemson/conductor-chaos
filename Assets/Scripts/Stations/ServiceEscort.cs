using ConductorChaos.Characters;
using ConductorChaos.Playground;
using UnityEngine;

namespace ConductorChaos.Stations
{
    public sealed class ServiceEscort : ServiceObjective
    {
        [SerializeField] private Rigidbody passenger;
        [SerializeField] private Transform outside, doorway, seat, destination;
        private Rigidbody wagon;
        private readonly RaycastHit[] floorHits = new RaycastHit[12];
        private bool aboard, travelled, delivered;
        // Depot (#239): oma mag in of op elk deel van de trein mee, niet alleen op haar stoel in het rijtuig.
        private TrainDrive train;
        internal void SetTrain(TrainDrive value) => train = value;

        public override int Target => 2;
        internal bool IsGrandpa => gameObject.scene.name == ServiceRun.FourthLevelScene;
        public override string Title => IsGrandpa ? GameLanguage.Text("Help opa op reis") : base.Title;
        public override string Instructions => IsGrandpa
            ? GameLanguage.Text("Open de perrondeur en help opa met je handen de wagon in. Breng hem na aankomst naar het eindperron.")
            : base.Instructions;
        public override bool IsConfigured => passenger && outside && doorway && seat && destination;
        public Transform Doorway => doorway;

        private TextMesh nameTag;

        // Vóór het spawnen: de server kiest dan meteen de vaste kleding van oma of opa.
        private void Awake()
        {
            if (!passenger) return;
            if (IsGrandpa) passenger.name = "Opa";
            if (passenger.TryGetComponent<PlaygroundPassenger>(out var npc)) npc.MakeEscort();
        }

        private void Start()
        {
            if (passenger && passenger.transform.childCount > 0)
                CharacterFace.OnModel(passenger.transform.GetChild(0));
        }

        // Naam boven het hoofd zolang de opdracht loopt, zodat niemand een andere oudere reiziger meeneemt.
        private void LateUpdate()
        {
            var run = ServiceRun.Active;
            var camera = Camera.main;
            bool shown = passenger && camera && run && run.gameObject.scene == gameObject.scene &&
                System.Linq.Enumerable.Contains(run.ActiveObjectives, this) && run.ProgressOf(this) < Target;
            if (nameTag) nameTag.gameObject.SetActive(shown);
            if (!shown) return;
            if (!nameTag) nameTag = Chaos.RaincoatLook.Label(transform, IsGrandpa ? "Opa" : "Oma", Vector3.zero);
            Vector3 above = passenger.position + Vector3.up * 1.55f;
            nameTag.transform.SetPositionAndRotation(above, camera.transform.rotation);
            // Ook van een afstand leesbaar.
            nameTag.transform.localScale = Vector3.one * Mathf.Clamp(Vector3.Distance(above, camera.transform.position) / 4f, 1f, 8f);
        }

        public override void BeginOnServer()
        {
            wagon = seat.GetComponentInParent<Rigidbody>();
            aboard = travelled = delivered = false;
        }

        public override void ObserveTravelOnServer() => travelled |= aboard;

        public override int ReadProgress(bool trainStoppedAtDestination)
        {
            aboard = IsAboard();
            if (trainStoppedAtDestination && travelled && !aboard)
            {
                Vector3 offset = passenger.position - destination.position;
                // Overal op het eindperron is goed, niet alleen vlak bij het afgesproken punt.
                var platform = ServiceRun.Active && ServiceRun.Active.Arrival ? ServiceRun.Active.Arrival.Platform : null;
                if (Mathf.Abs(offset.y) <= .75f && (Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude <= 2f * 2f ||
                    ServiceStation.Contains(platform, passenger.position + Vector3.up * .3f)))
                    delivered = true;
            }
            return delivered ? 2 : aboard || travelled ? 1 : 0;
        }

        private bool IsAboard()
        {
            if (train) return OnAnyTrainFloor();
            if (!wagon || Mathf.Abs(passenger.position.y - seat.position.y) > .45f) return false;
            Vector3 inward = Vector3.ProjectOnPlane(doorway.position - outside.position, Vector3.up).normalized;
            if (Vector3.Dot(passenger.position - doorway.position, inward) < .25f) return false;
            int count = Physics.RaycastNonAlloc(passenger.position + Vector3.up * .25f, Vector3.down, floorHits, .8f,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (floorHits[i].rigidbody == wagon && floorHits[i].normal.y > .55f) return true;
            return false;
        }

        private bool OnAnyTrainFloor()
        {
            int count = Physics.RaycastNonAlloc(passenger.position + Vector3.up * .25f, Vector3.down, floorHits, .8f,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody hit = floorHits[i].rigidbody;
                if (!hit || floorHits[i].normal.y <= .55f) continue;
                if (hit == train.LocomotiveBody) return true;
                foreach (var coupled in train.CoupledWagons)
                    if (coupled == hit) return true;
            }
            return false;
        }
    }
}
