using UnityEngine;

namespace MeridianMotion.Levels
{
    /// <summary>
    /// What a level element's prompt says (an interact prompt over a crate, a hint by a rope): on the element or a parent,
    /// it replaces the ability's own words or icon, or hides the prompt for it. Any level element can have one; what
    /// offers a prompt is the character's (its abilities), which reads this. Blank fields keep the ability's.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/Levels/Interaction Label")]
    public class InteractionLabel : MonoBehaviour
    {
        [Tooltip("What the prompt says when a press starts it (\"Push the cart\"). Blank: the ability's own")]
        [SerializeField] private string pressLabel = "";
        [Tooltip("What a hint says for it (\"Swing across\"). Blank: the ability's own")]
        [SerializeField] private string hintLabel = "";
        [Tooltip("The icon shown, by its name in the UI's icon library (\"crate\", \"rope\"). Blank: the ability's own")]
        [SerializeField] private string icon = "";
        [Tooltip("No prompt or hint for this element at all")]
        [SerializeField] private bool hidePrompt;

        public string PressLabel { get => pressLabel; set => pressLabel = value; }
        public string HintLabel { get => hintLabel; set => hintLabel = value; }
        public string Icon { get => icon; set => icon = value; }
        public bool HidesPrompt { get => hidePrompt; set => hidePrompt = value; }
    }
}
