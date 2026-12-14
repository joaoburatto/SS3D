using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Sources
{
    /// <summary>One named sprite in a DMI sheet: its directions and animation frames, and where its first frame sits.</summary>
    public sealed class DmiState
    {
        public DmiState(string name, int dirs, int frames, int firstIndex)
        {
            Name = name;
            Dirs = dirs;
            Frames = frames;
            FirstIndex = firstIndex;
        }

        public string Name { get; }

        /// <summary>1, 4 or 8: south, north, east, west, then the diagonals.</summary>
        public int Dirs { get; }

        public int Frames { get; }

        /// <summary>The sheet cell of its first frame, facing south, counting along rows from the top left.</summary>
        public int FirstIndex { get; }
    }

    /// <summary>
    /// What BYOND stores in a .dmi beside its pixels: the icon size and the states in sheet order, in the PNG's
    /// "Description" text chunk. The sheet holds every state's frames in that order, left to right and top to bottom.
    /// </summary>
    public sealed class DmiMetadata
    {
        private const string DescriptionKey = "Description";
        private const int DefaultSize = 32;

        private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        private readonly List<DmiState> _states;

        private DmiMetadata(int width, int height, List<DmiState> states)
        {
            Width = width;
            Height = height;
            _states = states;
        }

        public int Width { get; }

        public int Height { get; }

        public IReadOnlyList<DmiState> States => _states;

        /// <summary>Finds the Description chunk in a .dmi's bytes (zTXt, as BYOND writes it, or tEXt).</summary>
        public static bool TryRead(byte[] png, out DmiMetadata metadata)
        {
            metadata = null;
            if (png == null || png.Length < PngSignature.Length)
                return false;
            for (int i = 0; i < PngSignature.Length; i++)
            {
                if (png[i] != PngSignature[i])
                    return false;
            }

            int at = PngSignature.Length;
            while (at + 8 <= png.Length)
            {
                int length = (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
                string type = Encoding.ASCII.GetString(png, at + 4, 4);
                int data = at + 8;
                if (length < 0 || data + length > png.Length || type == "IEND")
                    return false;

                if ((type == "zTXt" || type == "tEXt") && TryReadText(png, data, length, type == "zTXt", out string key, out string text)
                    && key == DescriptionKey && text.Contains("# BEGIN DMI"))
                {
                    metadata = Parse(text);
                    return true;
                }

                at = data + length + 4;
            }

            return false;
        }

        /// <summary>Parses the Description text: <c>version</c>, <c>width</c>, <c>height</c>, then each <c>state</c>.</summary>
        public static DmiMetadata Parse(string description)
        {
            int width = DefaultSize;
            int height = DefaultSize;
            List<DmiState> states = new();
            string name = null;
            int dirs = 1;
            int frames = 1;
            int next = 0;
            foreach (string raw in description.Split('\n'))
            {
                int equals = raw.IndexOf('=');
                if (equals < 0)
                    continue;

                string key = raw.Substring(0, equals).Trim();
                string value = raw.Substring(equals + 1).Trim();
                switch (key)
                {
                    case "width" when name == null:
                        width = ParseInt(value, DefaultSize);
                        break;
                    case "height" when name == null:
                        height = ParseInt(value, DefaultSize);
                        break;
                    case "state":
                        if (name != null)
                            next = Add(states, name, dirs, frames, next);
                        name = value.Trim('"');
                        dirs = 1;
                        frames = 1;
                        break;
                    case "dirs":
                        dirs = Mathf.Max(1, ParseInt(value, 1));
                        break;
                    case "frames":
                        frames = Mathf.Max(1, ParseInt(value, 1));
                        break;
                }
            }

            if (name != null)
                Add(states, name, dirs, frames, next);
            return new DmiMetadata(width, height, states);
        }

        /// <summary>The state called <paramref name="name"/>; null when the sheet has none.</summary>
        public DmiState Find(string name)
        {
            foreach (DmiState state in _states)
            {
                if (state.Name == name)
                    return state;
            }

            return null;
        }

        /// <summary>
        /// The sheet cell of one frame. <paramref name="dir"/> counts in DMI order (south, north, east, west, …) and wraps
        /// to the state's own directions.
        /// </summary>
        public static int IconIndex(DmiState state, int dir = 0, int frame = 0) =>
            state.FirstIndex + (Mathf.Clamp(frame, 0, state.Frames - 1) * state.Dirs) + (Mathf.Max(0, dir) % state.Dirs);

        /// <summary>A sheet cell's pixels, measured from the image's top left as the file stores it.</summary>
        public RectInt CellRect(int index, int imageWidth)
        {
            int columns = Mathf.Max(1, imageWidth / Width);
            return new RectInt(index % columns * Width, index / columns * Height, Width, Height);
        }

        private static int Add(List<DmiState> states, string name, int dirs, int frames, int firstIndex)
        {
            states.Add(new DmiState(name, dirs, frames, firstIndex));
            return firstIndex + (dirs * frames);
        }

        private static int ParseInt(string value, int fallback) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : fallback;

        private static bool TryReadText(byte[] png, int data, int length, bool compressed, out string key, out string text)
        {
            key = null;
            text = null;
            int nul = Array.IndexOf(png, (byte)0, data, length);
            if (nul < 0)
                return false;

            key = Encoding.ASCII.GetString(png, data, nul - data);
            int body = nul + 1;
            int end = data + length;
            if (!compressed)
            {
                text = Encoding.UTF8.GetString(png, body, end - body);
                return true;
            }

            // A compression-method byte, then a zlib stream: its 2-byte header, deflate data and a checksum.
            int stream = body + 1 + 2;
            if (stream > end)
                return false;

            try
            {
                using MemoryStream input = new(png, stream, end - stream);
                using DeflateStream deflate = new(input, CompressionMode.Decompress);
                using StreamReader reader = new(deflate, Encoding.UTF8);
                text = reader.ReadToEnd();
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }
    }
}
