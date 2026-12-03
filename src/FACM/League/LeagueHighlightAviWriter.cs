using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FACM.League
{
    // Bounded single-stream MJPEG AVI. Independent JPEG frames are all keyframes.
    internal sealed class LeagueHighlightAviWriter : IDisposable
    {
        private readonly BinaryWriter _output;
        private readonly List<(int Offset, int Length)> _frames = new List<(int, int)>();
        private readonly long _riff, _movi, _count, _length;

        internal LeagueHighlightAviWriter(Stream output, int width, int height, int framesPerSecond)
        {
            if (width <= 0 || width > 960 || height <= 0 || height > 540 || framesPerSecond < 1 || framesPerSecond > 12)
                throw new ArgumentOutOfRangeException(nameof(width));
            _output = new BinaryWriter(output, Encoding.ASCII, true);
            _riff = Begin("RIFF"); Code("AVI ");
            var headers = Begin("LIST"); Code("hdrl");
            var main = Begin("avih");
            Number(1000000 / framesPerSecond, 0, 0, 0x10);
            _count = Position; Number(0, 0, 1, 0, width, height, 0, 0, 0, 0);
            Finish(main);
            var stream = Begin("LIST"); Code("strl");
            var streamHeader = Begin("strh");
            Code("vids"); Code("MJPG"); Number(0, 0, 0, 1, framesPerSecond, 0);
            _length = Position; Number(0, 0, -1, 0);
            _output.Write((short)0); _output.Write((short)0); _output.Write((short)width); _output.Write((short)height);
            Finish(streamHeader);
            var format = Begin("strf");
            Number(40, width, height); _output.Write((short)1); _output.Write((short)24);
            Code("MJPG"); Number(width * height * 3, 0, 0, 0, 0);
            Finish(format); Finish(stream); Finish(headers);
            _movi = Begin("LIST"); Code("movi");
        }

        private long Position => _output.BaseStream.Position;
        private void Code(string value) => _output.Write(Encoding.ASCII.GetBytes(value));
        private void Number(params int[] values) { foreach (var value in values) _output.Write(value); }
        private long Begin(string name) { Code(name); var start = Position; _output.Write(0); return start; }
        private void Finish(long start) => Patch(start, checked((int)(Position - start - 4)));

        private void Patch(long position, int value)
        {
            var end = Position;
            _output.BaseStream.Position = position;
            _output.Write(value);
            _output.BaseStream.Position = end;
        }

        internal void AddFrame(byte[] jpeg)
        {
            if (jpeg == null || jpeg.Length < 4 || jpeg.Length > 1024 * 1024 || _frames.Count >= 24) throw new InvalidDataException("Invalid highlight frame.");
            var offset = checked((int)(Position - _movi - 4));
            Code("00dc"); _output.Write(jpeg.Length); _output.Write(jpeg);
            if ((jpeg.Length & 1) != 0) _output.Write((byte)0);
            _frames.Add((offset, jpeg.Length));
        }

        internal void Complete()
        {
            Finish(_movi);
            var index = Begin("idx1");
            foreach (var frame in _frames) { Code("00dc"); Number(0x10, frame.Offset, frame.Length); }
            Finish(index); Finish(_riff);
            Patch(_count, _frames.Count); Patch(_length, _frames.Count);
            _output.Flush();
        }

        public void Dispose() { _output.Dispose(); }
    }
}
