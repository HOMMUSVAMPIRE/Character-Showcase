using MeridianMotion.Characters;
using MeridianMotion.UI;
using UnityEngine;

namespace MeridianMotion.CharacterUI
{
    /// <summary>
    /// The bridge from the player's character to the HUD's minimap: each frame, the scene's minimap (MinimapView: the
    /// Minimap, or the first found) is centred on the character's feet, its arrow turned to the way it faces (its
    /// physics pose). The minimap's picture is the game's (its Source: the showcase's level map). Set Up Scene adds one to
    /// every scene it sets up; a scene with no minimap leaves it idle.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Character UI/Minimap Link")]
    public class MinimapLink : PlayerCharacterLink
    {
        // How often (frames) it looks for a minimap while there's none (one may be added later: the HUD's, as it starts).
        private const int LookEvery = 30;

        [Tooltip("The minimap it drives (empty: the first in the scene)")]
        [SerializeField] private MinimapView minimap;

        /// <summary>The minimap it drives.</summary>
        public MinimapView Minimap { get => minimap; set => minimap = value; }

        private void LateUpdate()
        {
            if (minimap == null)
            {
                if (Time.frameCount % LookEvery != 0) { return; }
                minimap = FindAnyObjectByType<MinimapView>();
                if (minimap == null) { return; }
            }
            MMotionMotor motor = Motor;
            if (motor == null) { return; }
            MMotionMotor.GetPhysicsPose(motor.transform, out Vector3 feet, out Quaternion rotation);
            minimap.SetPlayer(feet, rotation.eulerAngles.y);
        }
    }
}
