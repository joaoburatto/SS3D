using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Comms;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The /tg/station SFX pass (Tools/sound-bible/sfx-choices.json): every clip code plays by id is registered and
    /// mono, so it plays positionally, and storage rustles only when it's carried.
    /// </summary>
    public class TgSfxAudioTests
    {
        private static IEnumerable<string> PlayedById()
        {
            yield return AtmosAudioTrackIds.SpaceWind;
            yield return HandheldLightAudioTrackIds.On;
            yield return HandheldLightAudioTrackIds.Off;
            yield return LightSwitchAudioTrackIds.On;
            yield return LightSwitchAudioTrackIds.Off;
            foreach (string id in StorageAudio.Rustle) yield return id;
            yield return LockerAudioTrackIds.Door;
            yield return LockerAudioTrackIds.LockToggle;
            yield return DisposalSubSystem.DisposalFlushClip;
            yield return ConsoleAudio.TerminalOn;
            yield return ConsoleAudio.TerminalOff;
            foreach (string id in ConsoleAudio.TerminalType) yield return id;
            yield return ConsoleAudio.DeniedBeep;
            yield return ConsoleAudio.SynthYes;
            yield return ConsoleAudio.BuzzSigh;
            yield return ConsoleAudio.Ping;
            yield return ConsoleAudio.Click;
            yield return CommsAudioTrackIds.StationAnnounce;
        }

        [Test]
        public void EveryTgClip_IsRegistered_AndMono()
        {
            SS3D.Data.AssetDatabases.AssetDatabase sounds =
                AssetDatabase.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Sounds.asset");
            foreach (string id in PlayedById())
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                Assert.IsNotEmpty(path, $"{id} is an imported clip");
                Assert.IsTrue(sounds.Assets.ContainsKey(id), $"{path} is registered in Sounds.asset");
                AudioImporter importer = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(importer.forceToMono, $"{path} imports mono, so it plays positionally");
            }
        }

        [TestCase("Assets/Content/WorldObjects/Items/Clothing/Backpack.prefab", true)]
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab", false)]
        public void Storage_RustlesOnlyWhenCarried(string prefabPath, bool rustles)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            AttachedContainer storage = prefab.GetComponentsInChildren<AttachedContainer>(true).First(container => container.HasUi);
            Assert.AreEqual(rustles, StorageAudio.IsCarriedStorage(storage));
        }
    }
}
