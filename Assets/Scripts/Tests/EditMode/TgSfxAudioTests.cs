using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Comms;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Health;
using SS3D.Systems.Health.Interactions;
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
            foreach (string id in MeleeAudio.Punch) yield return id;
            foreach (string id in MeleeAudio.BluntHit) yield return id;
            foreach (string id in MeleeAudio.BladeHit) yield return id;
            foreach (string id in MeleeAudio.StunHit) yield return id;
            yield return MeleeAudio.Miss;
            foreach (string id in HealthAudioTrackIds.MaleScreams) yield return id;
            foreach (string id in HealthAudioTrackIds.BodyFall) yield return id;
            yield return HealthAudioTrackIds.HelpUp;
            yield return AudioTrackIds.HeartbeatSlow;
            yield return AudioTrackIds.HeartbeatFast;
            foreach (string id in CombatAudioTrackIds.GunFire) yield return id;
            foreach (string id in CombatAudioTrackIds.SoundsFor(FirearmSoundSet.Pistol).Fire) yield return id;
            foreach (string id in CombatAudioTrackIds.MagazineOutFull) yield return id;
            foreach (string id in CombatAudioTrackIds.MagazineOutEmpty) yield return id;
            foreach (string id in CombatAudioTrackIds.MagazineIn) yield return id;
            foreach (string id in CombatAudioTrackIds.Cock) yield return id;
            foreach (string id in CombatAudioTrackIds.BulletFleshHit) yield return id;
            foreach (string id in CombatAudioTrackIds.LaserFire) yield return id;
            foreach (string id in CombatAudioTrackIds.IonFire) yield return id;
            yield return CombatAudioTrackIds.EnergyReady;
            yield return CombatAudioTrackIds.FlameIgnite;
            yield return CombatAudioTrackIds.FlameExtinguish;
            yield return FuelPowerGenerator.GeneratorStart;
            foreach (string id in FuelPowerGenerator.GeneratorRunning) yield return id;
            yield return FuelPowerGenerator.GeneratorEnd;
            yield return DefibrillatorAudio.Zap;
            yield return DefibrillatorAudio.Success;
            yield return DefibrillatorAudio.Failed;
            foreach (string id in ConstructionToolAudio.Welder) yield return id;
            foreach (string id in ConstructionToolAudio.Crowbar) yield return id;
            yield return ConstructionToolAudio.Placed;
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

        [Test]
        public void EachMeleeWeapon_HitsWithItsOwnSound()
        {
            Assert.AreSame(MeleeAudio.Punch, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Fists));
            Assert.AreSame(MeleeAudio.BluntHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Crowbar));
            Assert.AreSame(MeleeAudio.BluntHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Improvised));
            Assert.AreSame(MeleeAudio.BladeHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.Hatchet));
            Assert.AreSame(MeleeAudio.BladeHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.KitchenKnife));
            Assert.AreSame(MeleeAudio.StunHit, MeleeAudio.HitClipsFor(MeleeWeaponProfile.StunBaton));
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
