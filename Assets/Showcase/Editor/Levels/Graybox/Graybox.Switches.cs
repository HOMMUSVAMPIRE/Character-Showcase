using MeridianMotion.Levels.EditorTools;
using UnityEngine;

namespace MeridianMotion.Showcase.Levels
{
    // Switches and the gates they open. As the other mechanics, fixtures named for what they are with their settings
    // after the name, which LevelFixtureSetup turns into the level elements (LevelSwitch, SwitchedGate).
    public static partial class Graybox
    {
        /// <summary>How a switch's name starts.</summary>
        public const string SwitchPrefix = LevelFixtureSetup.SwitchPrefix;
        /// <summary>How a switched gate's name starts.</summary>
        public const string SwitchedGatePrefix = LevelFixtureSetup.SwitchedGatePrefix;

        /// <summary>
        /// A switch a character uses (the Using ability): a steel plate on a wall (its back at at, height above floor),
        /// facing out along facing, where a character stands to use it. kind: "toggle", a lever with an orange knob, thrown
        /// out while it's on; "once", a lever with a white knob, thrown once for good; "momentary", a cyan button, pressed in
        /// for hold seconds. on: a toggle that starts on. label: what its prompt says (blank: the ability's own). No
        /// collider: the wall behind it is what's met.
        /// </summary>
        [Piece]
        public static GameObject Switch(Transform parent, string id, Vector2 at, float floor, Vector2 facing, string kind = "toggle",
            float height = 1.1f, float hold = 3f, bool on = false, string label = "")
        {
            string name = $"{SwitchPrefix} | id={id} | kind={kind} | hold={F(hold)} | on={(on ? 1 : 0)}";
            if (!string.IsNullOrEmpty(label)) { name += $" | label={label}"; }
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            Vector3 front = new(facing.x, 0f, facing.y);
            Quaternion rotation = Quaternion.LookRotation(front.sqrMagnitude > 1e-6f ? front.normalized : Vector3.forward, Vector3.up);
            // The switch's point (what a hand reaches for) is the plate's front: the plate stands off the wall behind it.
            root.transform.SetLocalPositionAndRotation(new Vector3(at.x, floor + height, at.y) + rotation * new Vector3(0f, 0f, PlateDepth), rotation);

            var plate = new GrayboxMesh();
            plate.Box(GrayboxMaterial.Steel, new Vector3(-0.15f, -0.22f, -PlateDepth), new Vector3(0.15f, 0.22f, 0f), ends: true);
            plate.AddTo(root, root.name);

            var handle = new GameObject(LevelFixtureSetup.SwitchHandleName);
            handle.transform.SetParent(root.transform, false);
            var mesh = new GrayboxMesh();
            if (kind == "momentary")
            {
                // A button standing proud of the plate, pressed in while it's on.
                mesh.Box(GrayboxMaterial.Cyan, new Vector3(-0.07f, -0.07f, 0f), new Vector3(0.07f, 0.07f, 0.06f));
            }
            else
            {
                // A lever from a pivot low on the plate, leaning back toward the wall while it's off (thrown out by
                // LevelFixtureSetup.LeverThrow while it's on).
                handle.transform.SetLocalPositionAndRotation(new Vector3(0f, -0.08f, 0.03f), Quaternion.Euler(-LeverThrow / 2f, 0f, 0f));
                mesh.Box(GrayboxMaterial.Graphite, new Vector3(-0.025f, 0f, -0.025f), new Vector3(0.025f, 0.26f, 0.025f));
                mesh.Box(kind == "once" ? GrayboxMaterial.White : GrayboxMaterial.Accent, new Vector3(-0.05f, 0.24f, -0.05f), new Vector3(0.05f, 0.34f, 0.05f));
            }
            mesh.AddTo(handle, root.name + " Handle", moving: true);
            return root;
        }

        // How deep (m) a switch's plate is: it stands this far off the wall.
        private const float PlateDepth = 0.06f;
        // How far a lever's handle is thrown (degrees): its leaning back is half of it.
        private const float LeverThrow = LevelFixtureSetup.LeverThrow;

        /// <summary>
        /// A gate opened by switches: a steel slab (size, around centre, turned yaw degrees) with cyan bands, moving by travel
        /// (in its own axes) over time seconds while its switches (their ids, comma-separated) are on (all of them, with
        /// all), and back when they go off. A box collider; not static.
        /// </summary>
        [Piece]
        public static GameObject SwitchedGate(Transform parent, string switches, Vector3 centre, Vector3 size, Vector3 travel, float time,
            bool all = false, float yaw = 0f)
        {
            var gate = new GameObject($"{SwitchedGatePrefix} | switches={switches} | all={(all ? 1 : 0)} | travel={F(travel)} | time={F(time)}");
            gate.transform.SetParent(parent, false);
            gate.transform.SetLocalPositionAndRotation(centre, Quaternion.Euler(0f, yaw, 0f));
            Vector3 h = size / 2f;
            float band = Settings.mechanics.edgeBand;
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Steel, -h, h);
            foreach (float y in new[] { -h.y * 0.5f, h.y * 0.5f })
            {
                mesh.Box(GrayboxMaterial.Cyan, new Vector3(-h.x - 0.01f, y - band, -h.z - 0.01f), new Vector3(h.x + 0.01f, y + band, h.z + 0.01f), top: false, bottom: false);
            }
            mesh.AddTo(gate, gate.name, moving: true);
            gate.AddComponent<BoxCollider>().size = size;
            return gate;
        }
    }
}
