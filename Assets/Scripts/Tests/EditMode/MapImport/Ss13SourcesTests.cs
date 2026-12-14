using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using SS3D.Systems.Tile.MapImport;
using SS3D.Systems.Tile.MapImport.Sources;
using UnityEngine;

namespace SS3D.Tests.EditMode.MapImport
{
    /// <summary>
    /// What the SS13 Map Converter reads from an SS13 checkout to show a type's sprite (the icon and state its DM source
    /// declares, and the sheet layout a .dmi stores), and the folder tree its type list can show.
    /// </summary>
    public class Ss13SourcesTests
    {
        private const string DoorSource = @"
/obj/machinery/door
	icon = 'icons/obj/doors/doorint.dmi'
	icon_state = ""door1""

/obj/machinery/door/airlock
	icon_state = ""closed""

/obj/machinery/door/airlock/public
	icon = 'icons/obj/doors/airlocks/station/public.dmi'
";

        private const string DmiDescription = @"# BEGIN DMI
version = 4.0
	width = 32
	height = 48
state = ""closed""
	dirs = 4
	frames = 1
state = ""opening""
	dirs = 1
	frames = 6
	delay = 1,1,1,1,1,1
state = ""open""
	dirs = 4
	frames = 1
# END DMI
";

        [Test]
        public void TypeIcons_Subtype_InheritsIconAndStateByPath()
        {
            DmTypeIcons icons = Read(DoorSource);

            Assert.IsTrue(icons.TryResolve("/obj/machinery/door/airlock/public/glass", out string icon, out string state));
            Assert.AreEqual("icons/obj/doors/airlocks/station/public.dmi", icon);
            Assert.AreEqual("closed", state, "the state comes from the nearest parent that sets one");

            Assert.IsTrue(icons.TryResolve("/obj/machinery/door/airlock", out icon, out state));
            Assert.AreEqual("icons/obj/doors/doorint.dmi", icon);
            Assert.AreEqual("closed", state);
        }

        [Test]
        public void TypeIcons_ProcBodies_AreNotVars()
        {
            DmTypeIcons icons = Read(@"
/obj/item/thing
	icon = 'icons/obj/items.dmi'
	icon_state = ""thing""
	New()
		icon_state = ""in_a_nested_proc""

/obj/item/thing/New()
	..()
	icon_state = ""in_new""

/obj/item/thing/proc/update()
	icon_state = ""in_a_proc""

/obj/item/thing/attack_self(mob/user)
	if(user)
		icon_state = ""in_an_override""
");

            Assert.IsTrue(icons.TryResolve("/obj/item/thing", out string icon, out string state));
            Assert.AreEqual("icons/obj/items.dmi", icon);
            Assert.AreEqual("thing", state);
        }

        [Test]
        public void TypeIcons_NullIcon_StopsInheritance()
        {
            DmTypeIcons icons = Read(@"
/obj/effect
	icon = 'icons/effects/effects.dmi'

/obj/effect/landmark
	icon = null
");

            Assert.IsFalse(icons.TryResolve("/obj/effect/landmark/start", out _, out _));
            Assert.IsTrue(icons.TryResolve("/obj/effect/spawner", out string icon, out _));
            Assert.AreEqual("icons/effects/effects.dmi", icon);
        }

        [Test]
        public void TypeIcons_CommentBlocksAndComparisons_AreSkipped()
        {
            DmTypeIcons icons = Read(@"
/obj/item/a
	icon = 'icons/a.dmi' // trailing note
	icon_state = ""a""
/*
/obj/item/a
	icon = 'icons/commented_out.dmi'
*/
/obj/item/b
	icon_state == ""not_an_assignment""
");

            Assert.IsTrue(icons.TryResolve("/obj/item/a", out string icon, out string state));
            Assert.AreEqual("icons/a.dmi", icon);
            Assert.AreEqual("a", state);
            Assert.IsFalse(icons.TryResolve("/obj/item/b", out _, out _));
        }

        [Test]
        public void FindSourceRoot_IsTheNearestFolderWithCodeAndIcons()
        {
            string root = Path.Combine(Path.GetTempPath(), "ss3d-dm-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "code"));
                Directory.CreateDirectory(Path.Combine(root, "icons"));
                string maps = Path.Combine(root, "_maps", "map_files", "stations");
                Directory.CreateDirectory(maps);

                Assert.AreEqual(Path.GetFullPath(root), DmTypeIcons.FindSourceRoot(Path.Combine(maps, "boxstation.dmm")));
                Assert.IsNull(DmTypeIcons.FindSourceRoot(string.Empty));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Test]
        public void DmiParse_CountsEachStatesCells_InSheetOrder()
        {
            DmiMetadata metadata = DmiMetadata.Parse(DmiDescription);

            Assert.AreEqual(32, metadata.Width);
            Assert.AreEqual(48, metadata.Height);
            CollectionAssert.AreEqual(new string[] { "closed", "opening", "open" }, metadata.States.Select(s => s.Name).ToArray());
            CollectionAssert.AreEqual(new int[] { 0, 4, 10 }, metadata.States.Select(s => s.FirstIndex).ToArray());

            DmiState opening = metadata.Find("opening");
            Assert.AreEqual(6, opening.Frames);
            Assert.AreEqual(6, DmiMetadata.IconIndex(opening, 0, 2), "frame 2 of a one-direction state");
            Assert.AreEqual(13, DmiMetadata.IconIndex(metadata.Find("open"), 3), "west is the fourth direction");
            Assert.IsNull(metadata.Find("missing"));
        }

        [Test]
        public void DmiCellRect_CountsAlongRows_FromTheTopLeft()
        {
            DmiMetadata metadata = DmiMetadata.Parse(DmiDescription);

            Assert.AreEqual(new RectInt(96, 96, 32, 48), metadata.CellRect(13, 160));
            Assert.AreEqual(new RectInt(0, 0, 32, 48), metadata.CellRect(0, 160));
        }

        [Test]
        public void DmiTryRead_FindsTheCompressedDescription()
        {
            Assert.IsTrue(DmiMetadata.TryRead(Png(Chunk("zTXt", ZText("Description", DmiDescription))), out DmiMetadata metadata));
            Assert.AreEqual(3, metadata.States.Count);
            Assert.AreEqual(48, metadata.Height);

            Assert.IsTrue(DmiMetadata.TryRead(Png(Chunk("tEXt", Text("Description", DmiDescription))), out metadata));
            Assert.AreEqual(3, metadata.States.Count);

            Assert.IsFalse(DmiMetadata.TryRead(Png(Chunk("tEXt", Text("Comment", DmiDescription))), out _));
            Assert.IsFalse(DmiMetadata.TryRead(Encoding.ASCII.GetBytes("not a png at all"), out _));
        }

        [Test]
        public void TypeFolder_CountsWhatEachFolderHolds()
        {
            Ss13TypeFolder root = Ss13TypeFolder.Build(new Ss13TypeCount[]
            {
                Census("/obj/machinery/door/airlock", string.Empty, 10, CensusStatus.Converted),
                Census("/obj/machinery/door/airlock/glass", string.Empty, 5, CensusStatus.Unmapped),
                Census("/obj/machinery/door/firedoor", string.Empty, 3, CensusStatus.Unmapped),
                Census("/turf/simulated/floor/plasteel", "freezerfloor", 2, CensusStatus.Placeholder),
                Census("/turf/simulated/floor/plasteel", string.Empty, 7, CensusStatus.Converted),
            });

            CollectionAssert.AreEqual(new string[] { "obj", "turf" }, root.Children.Select(c => c.Name).ToArray());
            Ss13TypeFolder door = root.Children[0].Children[0].Children[0];
            Assert.AreEqual("/obj/machinery/door", door.Path);
            Assert.AreEqual(2, door.Depth);
            Assert.AreEqual(3, door.TypeCount);
            Assert.AreEqual(18, door.AtomCount);
            Assert.AreEqual(8, door.AtomsIn(CensusStatus.Unmapped));
            CollectionAssert.AreEqual(
                new string[] { "/obj/machinery/door/airlock", "/obj/machinery/door/airlock/glass", "/obj/machinery/door/firedoor" },
                door.AllTypes().Select(t => t.Path).ToArray());

            Ss13TypeFolder airlock = door.Children[0];
            Assert.IsFalse(airlock.IsLeaf, "it holds a subtype as well as its own type");
            Assert.IsTrue(airlock.Children[0].IsLeaf);
            Assert.IsTrue(door.Children[1].IsLeaf);

            Ss13TypeFolder plasteel = root.Children[1].Children[0].Children[0].Children[0];
            Assert.AreEqual(2, plasteel.Types.Count);
            Assert.IsFalse(plasteel.IsLeaf, "two icon states of one path are two types");
        }

        private static DmTypeIcons Read(string source)
        {
            DmTypeIcons icons = new();
            icons.Read(source.Replace("\r\n", "\n").Split('\n'));
            return icons;
        }

        private static Ss13TypeCount Census(string path, string iconState, int count, CensusStatus status) =>
            new(path, iconState) { Count = count, Status = status };

        private static byte[] Png(byte[] chunk)
        {
            List<byte> bytes = new() { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            bytes.AddRange(Chunk("IHDR", new byte[13]));
            bytes.AddRange(chunk);
            bytes.AddRange(Chunk("IEND", Array.Empty<byte>()));
            return bytes.ToArray();
        }

        // Length, type, data and a CRC the reader doesn't check.
        private static byte[] Chunk(string type, byte[] data)
        {
            List<byte> bytes = new() { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length };
            bytes.AddRange(Encoding.ASCII.GetBytes(type));
            bytes.AddRange(data);
            bytes.AddRange(new byte[4]);
            return bytes.ToArray();
        }

        private static byte[] Text(string key, string text) =>
            Encoding.ASCII.GetBytes(key).Append((byte)0).Concat(Encoding.UTF8.GetBytes(text)).ToArray();

        // The key, a NUL, compression method 0, then a zlib stream: header, deflate data, an Adler-32 left at zero.
        private static byte[] ZText(string key, string text)
        {
            using MemoryStream deflated = new();
            using (DeflateStream deflate = new(deflated, System.IO.Compression.CompressionLevel.Optimal, true))
            {
                byte[] raw = Encoding.UTF8.GetBytes(text);
                deflate.Write(raw, 0, raw.Length);
            }

            List<byte> bytes = new(Encoding.ASCII.GetBytes(key)) { 0, 0, 0x78, 0x9C };
            bytes.AddRange(deflated.ToArray());
            bytes.AddRange(new byte[4]);
            return bytes.ToArray();
        }
    }
}
