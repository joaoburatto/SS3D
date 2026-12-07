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
    /// needs the Addressables editor API (<see cref="ImportedItemPrefab.RegisterSound"/>). A clip whose file name
    /// already names another asset's reference (SS3D's own <c>Explosion1</c>, the <c>IonRifle</c> item) registers as
    /// <c>Tg</c> plus its file name (<see cref="ReferenceName"/>).
    /// </summary>
    public static class TgSfxSounds
    {
        public static readonly string[] Paths =
        {
            "Assets/Art/Sound/World/Ambience/Air/SpaceWind.ogg",
            "Assets/Art/Sound/Items/Functional/TG/MagIn.ogg",
            "Assets/Art/Sound/Items/Functional/TG/MagOut.ogg",
            "Assets/Art/Sound/Items/Storage/TG/Rustle1.ogg",
            "Assets/Art/Sound/Items/Storage/TG/Rustle2.ogg",
            "Assets/Art/Sound/Items/Storage/TG/Rustle3.ogg",
            "Assets/Art/Sound/Items/Storage/TG/Rustle4.ogg",
            "Assets/Art/Sound/Items/Storage/TG/Rustle5.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/Click.ogg",
            "Assets/Art/Sound/Furniture/Storage/TG/LockToggle.ogg",
            "Assets/Art/Sound/Furniture/Disposal/TG/DisposalFlush.ogg",
            "Assets/Art/Sound/World/Destruction/TG/Explosion1.ogg",
            "Assets/Art/Sound/World/Destruction/TG/Explosion2.ogg",
            "Assets/Art/Sound/World/Destruction/TG/Explosion3.ogg",
            "Assets/Art/Sound/World/Destruction/TG/ExplosionFar.ogg",
            "Assets/Art/Sound/World/Destruction/TG/ExplosionDistant.ogg",
            "Assets/Art/Sound/World/Destruction/TG/GlassKnock.ogg",
            "Assets/Art/Sound/World/Destruction/TG/GlassHit.ogg",
            "Assets/Art/Sound/World/Destruction/TG/GlassBr1.ogg",
            "Assets/Art/Sound/World/Destruction/TG/GlassBr2.ogg",
            "Assets/Art/Sound/World/Destruction/TG/GlassBr3.ogg",
            "Assets/Art/Sound/World/Destruction/TG/MeteorImpact.ogg",
            "Assets/Art/Sound/Items/Weapons/Explosive/TG/TerminalInsertDisc.ogg",
            "Assets/Art/Sound/Items/Weapons/Explosive/TG/Timer.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalOn.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalOff.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton01.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton02.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton03.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton04.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton05.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton06.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton07.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/TerminalButton08.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/DeniedBeep.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/SynthYes.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/BuzzSigh.ogg",
            "Assets/Art/Sound/Furniture/Machines/TG/Ping.ogg",
            "Assets/Art/Sound/UI/Comms/TG/Announce.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/Punch1.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/Punch2.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/Punch3.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/Punch4.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/GenHit1.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/GenHit2.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/GenHit3.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/BladeSlice.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/EGloves.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/PunchMiss.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Combat/TG/ThudSwoosh.ogg",
            "Assets/Art/Sound/Entities/Humanoid/TG/BodyFall1.ogg",
            "Assets/Art/Sound/Entities/Humanoid/TG/BodyFall2.ogg",
            "Assets/Art/Sound/Entities/Humanoid/TG/BodyFall3.ogg",
            "Assets/Art/Sound/Entities/Humanoid/TG/BodyFall4.ogg",
            "Assets/Art/Sound/Entities/Humanoids/Human/Vocal/Scream/TG/MaleScream1.ogg",
            "Assets/Art/Sound/Entities/Humanoids/Human/Vocal/Scream/TG/MaleScream2.ogg",
            "Assets/Art/Sound/Entities/Humanoids/Human/Vocal/Scream/TG/MaleScream3.ogg",
            "Assets/Art/Sound/Entities/Humanoids/Human/Vocal/Scream/TG/MaleScream4.ogg",
            "Assets/Art/Sound/Entities/Humanoids/Human/Vocal/Scream/TG/MaleScream5.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Personal/TG/SlowBeat.ogg",
            "Assets/Art/Sound/Entities/Humanoid/Personal/TG/FastBeat.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/Gunshot.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/Gunshot2.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/Gunshot3.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/Gunshot4.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineRemoveFull.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineRemoveEmpty1.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineRemoveEmpty2.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineRemoveEmpty3.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineRemoveEmpty4.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineInsertFull1.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineInsertFull2.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineInsertFull3.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineInsertFull4.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/MagazineInsertFull5.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/ChamberRound.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/SlideLock1.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/SlideLock2.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/SlideLock3.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/SlideLock4.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/SlideLock5.ogg",
            "Assets/Art/Sound/Items/Weapons/Firearms/TG/Pierce.ogg",
            "Assets/Art/Sound/Items/Weapons/Energy/TG/Laser.ogg",
            "Assets/Art/Sound/Items/Weapons/Energy/TG/IonRifle.ogg",
            "Assets/Art/Sound/Items/Weapons/Energy/TG/Empty.ogg",
            "Assets/Art/Sound/Items/Weapons/Flamethrower/TG/WelderActivate.ogg",
            "Assets/Art/Sound/Items/Weapons/Flamethrower/TG/WelderDeactivate.ogg",
            "Assets/Art/Sound/Furniture/Machines/Engineering/TG/GeneratorStart.ogg",
            "Assets/Art/Sound/Furniture/Machines/Engineering/TG/GeneratorMid1.ogg",
            "Assets/Art/Sound/Furniture/Machines/Engineering/TG/GeneratorMid2.ogg",
            "Assets/Art/Sound/Furniture/Machines/Engineering/TG/GeneratorMid3.ogg",
            "Assets/Art/Sound/Furniture/Machines/Engineering/TG/GeneratorEnd.ogg",
            "Assets/Art/Sound/Items/Medical/TG/DefibZap.ogg",
            "Assets/Art/Sound/Items/Medical/TG/DefibSuccess.ogg",
            "Assets/Art/Sound/Items/Medical/TG/DefibFailed.ogg",
            "Assets/Art/Sound/Items/Tools/TG/Welder.ogg",
            "Assets/Art/Sound/Items/Tools/TG/Welder2.ogg",
            "Assets/Art/Sound/Items/Tools/TG/Crowbar.ogg",
            "Assets/Art/Sound/Items/Tools/TG/Deconstruct.ogg",
        };

        /// <summary>Registers every clip in <see cref="Paths"/>. Returns how many.</summary>
        public static int RegisterSounds()
        {
            foreach (string path in Paths)
            {
                ImportedItemPrefab.RegisterSound(path, ReferenceName(path));
            }

            AssetDatabase.SaveAssets();
            return Paths.Length;
        }

        /// <summary>The clip's file name, or <c>Tg</c> plus it when that name already belongs to another asset.</summary>
        public static string ReferenceName(string path)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            return ImportedItemPrefab.IsReferenceNameFree(name, AssetDatabase.AssetPathToGUID(path)) ? name : "Tg" + name;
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
