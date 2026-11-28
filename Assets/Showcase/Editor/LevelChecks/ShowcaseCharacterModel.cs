using MeridianMotion.Characters;
using MeridianMotion.EditorTools;
using UnityEditor;
using UnityEngine;

namespace MeridianMotion.Showcase.LevelChecks
{
    /// <summary>
    /// The showcase's character model: the one place that names it. The Character prefab keeps the package's own model
    /// (the mannequin), since nothing that ships may name the showcase's content; the showcase's scenes spawn the
    /// Character prefab with this model instead, and its levels are sized for that character. So it's what Set Up Scene
    /// gives a showcase scene's spawner when no model was chosen (registered with CharacterSceneSetup.AfterSettingUp, as
    /// the showcase HUD and the Tutorial Ring are; a model chosen still wins), and whose body the movement envelope is
    /// measured with (MovementEnvelopeWriter). Here, beside the envelope, since the levels' checks are what it decides.
    /// </summary>
    [InitializeOnLoad]
    public static class ShowcaseCharacterModel
    {
        /// <summary>The model source's GUID (Assets/Showcase/Models/Humanoid/MeridianComplexSuit/base_basic_shaded.asset): found by it, so moving the model keeps it.</summary>
        public const string SourceGuid = "e3a30bb6ba9e54e7d89c6706a3949eff";
        /// <summary>Where the showcase's scenes are: only they get this model.</summary>
        public const string ScenesFolder = "Assets/Showcase/Scenes/";

        static ShowcaseCharacterModel() => CharacterSceneSetup.AfterSettingUp += GiveModel;

        /// <summary>The showcase's character model, or null if it isn't in the project (or isn't a model source).</summary>
        public static CharacterModelSource Source
        {
            get
            {
                string path = AssetDatabase.GUIDToAssetPath(SourceGuid);
                return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<CharacterModelSource>(path);
            }
        }

        /// <summary>Whether a scene (by its path) is one of the showcase's levels.</summary>
        public static bool IsShowcaseScene(string path) => !string.IsNullOrEmpty(path) && path.StartsWith(ScenesFolder);

        /// <summary>Gives a showcase scene's spawner the showcase's model, if Set Up Scene was given none (see the class).</summary>
        public static void GiveModel(CharacterSceneSetup.SetupContext context)
        {
            CharacterSpawner spawner = context.spawner;
            if (!IsShowcaseScene(context.scene.path) || spawner == null || spawner.ModelSource != null) { return; }
            CharacterModelSource source = Source;
            if (source == null)
            {
                context.notes.Add($"The showcase's character model (GUID {SourceGuid}) isn't in the project, so the character keeps its prefab's own model.");
                return;
            }
            if (context.withUndo) { Undo.RecordObject(spawner, "Set Up Scene"); }
            spawner.ModelSource = source;
            EditorUtility.SetDirty(spawner);
            context.notes.Add($"The character has the showcase's model, '{source.name}'.");
        }
    }
}
