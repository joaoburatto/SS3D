#if UNITY_EDITOR
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Registers the /tg/station SFX that code plays by id (Tools/sound-bible/sfx-choices.json, the owner's picks) in the
    /// Sounds database. Clips that only an asset references, such as ambience tracks, need no entry. Idempotent; add a
    /// clip's path here when a change starts playing it by id. It lives in this editor assembly because registering
    /// needs the Addressables editor API (<see cref="ImportedItemPrefab.RegisterSound"/>).
    /// </summary>
    public static class TgSfxSounds
    {
        public static readonly string[] Paths =
        {
            "Assets/Art/Sound/World/Ambience/Air/SpaceWind.ogg",
            "Assets/Art/Sound/Items/Functional/TG/MagIn.ogg",
            "Assets/Art/Sound/Items/Functional/TG/MagOut.ogg",
        };

        /// <summary>Registers every clip in <see cref="Paths"/>. Returns how many.</summary>
        public static int RegisterSounds()
        {
            foreach (string path in Paths)
            {
                ImportedItemPrefab.RegisterSound(path);
            }

            AssetDatabase.SaveAssets();
            return Paths.Length;
        }

        /// <summary>BatchMode entry: <c>-executeMethod SS3D.Systems.Entities.Editor.TgSfxSounds.RegisterSoundsBatch</c></summary>
        public static void RegisterSoundsBatch()
        {
            UnityEngine.Debug.Log($"[TgSfxSounds] Registered {RegisterSounds()} clip(s).");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }
    }
}
#endif
