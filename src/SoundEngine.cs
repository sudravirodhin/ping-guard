using System;
using System.IO;
using System.Media;
using System.Text;

namespace PingGuard
{
    public sealed class SoundEngine : IDisposable
    {
        private const int SampleRate = 44100;
        private readonly object _sync = new object();
        private SoundPlayer _activePlayer;
        private MemoryStream _activeStream;
        private string _cachedPresetKey;
        private byte[] _cachedPresetWav;
        private bool _disposed;

        private sealed class ToneNote
        {
            public double FreqHz;
            public int DurationMs;
            public int GapAfterMs;
            public double Gain;

            public ToneNote(double freqHz, int durationMs, int gapAfterMs, double gain)
            {
                FreqHz = freqHz;
                DurationMs = durationMs;
                GapAfterMs = gapAfterMs;
                Gain = gain;
            }
        }

        public void PlayPresetOrCustom(string preset, string customWavPath, int volumePercent, bool isRepeat)
        {
            if (volumePercent <= 0)
            {
                return;
            }

            if (string.Equals(preset, "None", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!string.IsNullOrEmpty(customWavPath) && File.Exists(customWavPath) &&
                (string.Equals(preset, "Custom", StringComparison.OrdinalIgnoreCase) || !isRepeat))
            {
                if (TryPlayCustomWav(customWavPath, volumePercent))
                {
                    return;
                }
            }

            string cacheKey = (preset ?? string.Empty).Trim().ToLowerInvariant() + "|" + volumePercent + "|" + (isRepeat ? "1" : "0");
            byte[] wav = null;
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                if (string.Equals(_cachedPresetKey, cacheKey, StringComparison.Ordinal) && _cachedPresetWav != null)
                {
                    wav = _cachedPresetWav;
                }
            }

            if (wav == null)
            {
                wav = BuildPresetWavBytes(preset, volumePercent, isRepeat);
                if (wav != null && wav.Length > 0)
                {
                    lock (_sync)
                    {
                        if (!_disposed)
                        {
                            _cachedPresetKey = cacheKey;
                            _cachedPresetWav = wav;
                        }
                    }
                }
            }

            if (wav == null || wav.Length == 0)
            {
                return;
            }
            PlayWavBytes(wav);
        }

        public static byte[] BuildPresetWavBytes(string preset, int volumePercent, bool isRepeat)
        {
            if (volumePercent <= 0 || string.Equals(preset, "None", StringComparison.OrdinalIgnoreCase))
            {
                return new byte[0];
            }

            double scale = Math.Max(0.0, Math.Min(1.0, volumePercent / 100.0));
            if (isRepeat)
            {
                scale *= 0.75;
            }

            ToneNote[] notes;
            if (string.Equals(preset, "Rise", StringComparison.OrdinalIgnoreCase))
            {
                notes = new ToneNote[]
                {
                    new ToneNote(659.25, 130, 35, 0.42), // E5
                    new ToneNote(880.00, 175, 0,  0.48)  // A5
                };
            }
            else if (string.Equals(preset, "SoftChime", StringComparison.OrdinalIgnoreCase))
            {
                notes = new ToneNote[]
                {
                    new ToneNote(783.99, 130, 30, 0.36), // G5
                    new ToneNote(1046.50, 160, 0, 0.38)  // C6
                };
            }
            else if (string.Equals(preset, "DoublePing", StringComparison.OrdinalIgnoreCase))
            {
                notes = new ToneNote[]
                {
                    new ToneNote(880.00, 110, 50, 0.40), // A5
                    new ToneNote(880.00, 120, 0,  0.42)  // A5
                };
            }
            else if (string.Equals(preset, "GentleTap", StringComparison.OrdinalIgnoreCase))
            {
                notes = new ToneNote[]
                {
                    new ToneNote(659.25, 170, 0, 0.34)   // E5
                };
            }
            else
            {
                notes = new ToneNote[]
                {
                    new ToneNote(783.99, 130, 30, 0.36),
                    new ToneNote(1046.50, 160, 0, 0.38)
                };
            }

            return SynthesizePcm16MonoWav(notes, scale);
        }

        private static byte[] SynthesizePcm16MonoWav(ToneNote[] notes, double volumeScale)
        {
            int totalSamples = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                totalSamples += (int)Math.Round(SampleRate * (notes[i].DurationMs / 1000.0));
                totalSamples += (int)Math.Round(SampleRate * (notes[i].GapAfterMs / 1000.0));
            }

            int dataBytes = totalSamples * 2;
            byte[] wav = new byte[44 + dataBytes];

            using (MemoryStream ms = new MemoryStream(wav))
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.ASCII))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);               // PCM
                bw.Write((short)1);               // Mono
                bw.Write(SampleRate);
                bw.Write(SampleRate * 2);         // ByteRate
                bw.Write((short)2);               // BlockAlign
                bw.Write((short)16);              // BitsPerSample
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);

                int attackSamples = (int)(SampleRate * 0.012);
                for (int i = 0; i < notes.Length; i++)
                {
                    ToneNote note = notes[i];
                    int noteSamples = (int)Math.Round(SampleRate * (note.DurationMs / 1000.0));
                    int gapSamples = (int)Math.Round(SampleRate * (note.GapAfterMs / 1000.0));
                    double omega = 2.0 * Math.PI * note.FreqHz / SampleRate;

                    for (int s = 0; s < noteSamples; s++)
                    {
                        double env = s < attackSamples
                            ? (double)s / Math.Max(1, attackSamples)
                            : Math.Exp(-4.2 * (double)(s - attackSamples) / Math.Max(1, noteSamples - attackSamples));

                        double wave = Math.Sin(omega * s) + 0.18 * Math.Sin(2.0 * omega * s);
                        double sampleFloat = wave * env * note.Gain * volumeScale * 32767.0;
                        int sampleInt = (int)Math.Round(sampleFloat);
                        if (sampleInt > 32767) sampleInt = 32767;
                        if (sampleInt < -32768) sampleInt = -32768;
                        bw.Write((short)sampleInt);
                    }

                    for (int g = 0; g < gapSamples; g++)
                    {
                        bw.Write((short)0);
                    }
                }
            }

            return wav;
        }

        private bool TryPlayCustomWav(string path, int volumePercent)
        {
            try
            {
                byte[] raw = File.ReadAllBytes(path);
                byte[] scaled;
                if (TryScalePcm16Wav(raw, volumePercent, out scaled))
                {
                    PlayWavBytes(scaled);
                    return true;
                }

                lock (_sync)
                {
                    if (_disposed) return true;
                    DisposeActiveLocked();
                    _activePlayer = new SoundPlayer(path);
                    _activePlayer.Play();
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        internal static bool TryScalePcm16Wav(byte[] wavBytes, int volumePercent, out byte[] scaledBytes)
        {
            scaledBytes = null;
            if (wavBytes == null || wavBytes.Length < 44)
            {
                return false;
            }
            if (wavBytes[0] != 'R' || wavBytes[1] != 'I' || wavBytes[2] != 'F' || wavBytes[3] != 'F' ||
                wavBytes[8] != 'W' || wavBytes[9] != 'A' || wavBytes[10] != 'V' || wavBytes[11] != 'E')
            {
                return false;
            }

            short audioFormat = 0;
            short bitsPerSample = 0;
            int dataOffset = -1;
            int dataSize = 0;

            int pos = 12;
            while (pos + 8 <= wavBytes.Length)
            {
                string chunkId = Encoding.ASCII.GetString(wavBytes, pos, 4);
                int chunkSize = BitConverter.ToInt32(wavBytes, pos + 4);
                int payloadOffset = pos + 8;
                if (chunkSize < 0 || payloadOffset + chunkSize > wavBytes.Length)
                {
                    break;
                }

                if (chunkId == "fmt " && chunkSize >= 16)
                {
                    audioFormat = BitConverter.ToInt16(wavBytes, payloadOffset);
                    bitsPerSample = BitConverter.ToInt16(wavBytes, payloadOffset + 14);
                }
                else if (chunkId == "data")
                {
                    dataOffset = payloadOffset;
                    dataSize = chunkSize;
                    break;
                }

                pos = payloadOffset + chunkSize + (chunkSize & 1);
            }

            if (audioFormat != 1 || bitsPerSample != 16 || dataOffset < 0 || dataSize <= 0)
            {
                return false;
            }

            scaledBytes = new byte[wavBytes.Length];
            Buffer.BlockCopy(wavBytes, 0, scaledBytes, 0, wavBytes.Length);
            double scale = Math.Max(0.0, Math.Min(1.0, volumePercent / 100.0));

            int end = Math.Min(scaledBytes.Length - 1, dataOffset + dataSize - 1);
            for (int i = dataOffset; i < end; i += 2)
            {
                short sample = (short)(scaledBytes[i] | (scaledBytes[i + 1] << 8));
                int v = (int)Math.Round(sample * scale);
                if (v > 32767) v = 32767;
                if (v < -32768) v = -32768;
                short clamped = (short)v;
                scaledBytes[i] = (byte)(clamped & 0xFF);
                scaledBytes[i + 1] = (byte)((clamped >> 8) & 0xFF);
            }
            return true;
        }

        private void PlayWavBytes(byte[] wav)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                DisposeActiveLocked();
                _activeStream = new MemoryStream(wav, false);
                _activePlayer = new SoundPlayer(_activeStream);
                _activePlayer.Play();
            }
        }

        private void DisposeActiveLocked()
        {
            if (_activePlayer != null)
            {
                try
                {
                    _activePlayer.Stop();
                    _activePlayer.Dispose();
                }
                catch
                {
                }
                _activePlayer = null;
            }
            if (_activeStream != null)
            {
                try
                {
                    _activeStream.Dispose();
                }
                catch
                {
                }
                _activeStream = null;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                DisposeActiveLocked();
            }
        }
    }
}
