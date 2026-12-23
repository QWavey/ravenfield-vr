using System;
using System.Collections.Generic;
using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Net
{
    /// <summary>
    /// Proximity voice between the players (the user, 2026-11-14: "Yes ofcourse. but default its off bc we use dc. also the user
    /// should be able to select his device"): the chosen microphone recorded at 16 kHz, sent only while the player speaks (a level
    /// gate with a short hold), 20 ms at a time packed 4:1 (IMA ADPCM, about 8 kB a second), and played at the other player's
    /// soldier's head, louder near and quieter far (in the menu, plainly). Off unless <see cref="VRConfig.VoiceChat"/> is on: then
    /// both sent and heard; off, neither.
    /// </summary>
    internal static class NetVoice
    {
        /// <summary>This player's side while his soldier was last on the field (-1: none yet): the voice's side between spawns.</summary>
        private static int _ownSide = -1;

        internal const int Rate = 16000, FrameSamples = 320; // 20 ms
        private const float HearFor = 75f; // metres: a voice past this goes to nobody there (heard to 70 m: the frames past it were played silent; wave 55)
        private const float HoldOpen = 0.35f; // seconds the gate stays open after the voice drops under it

        private static string _device;
        private static AudioClip _mic;
        private static int _readAt;
        private static float[] _micBuffer = new float[4096];
        private static readonly List<float> Pending = new List<float>(FrameSamples * 4);
        private static int _micRate = Rate;
        private static float _resampleAt;
        private static float _openUntil;
        private static byte _seq;
        private static readonly NetWriter Out = new NetWriter(256);
        private static readonly short[] FrameIn = new short[FrameSamples];
        private static readonly byte[] Packed = new byte[FrameSamples / 2];

        /// <summary>The microphones Windows has (for the settings' choice), the default one first as "".</summary>
        internal static string[] Devices(bool fresh = false)
        {
            // (Looked up again once a second at most, or when the settings step through them: a new array each read.)
            if (fresh || _devices == null || Time.unscaledTime - _devicesAt > 1f)
            {
                _devicesAt = Time.unscaledTime;
                try
                {
                    _devices = Microphone.devices ?? new string[0];
                }
                catch (Exception)
                {
                    _devices = new string[0];
                }
            }
            return _devices;
        }

        private static string[] _devices;
        private static float _devicesAt = -10f;

        /// <summary>Whether this player is speaking now (the gate open): for the wrist or a sign.</summary>
        internal static bool Speaking => _mic != null && Time.unscaledTime < _openUntil;

        /// <summary>Once a frame with a session connected: the microphone read and sent, and the voices heard kept at their heads.</summary>
        internal static void Update(NetSession session)
        {
            bool on = VRConfig.VoiceChat.Value && session != null && session.State == NetState.Connected && session.PlayerCount > 1;
            if (!on)
            {
                StopMic();
                if (Voices.Count > 0)
                {
                    Clear();
                }
                return;
            }
            KeepMic();
            Capture(session);
            foreach (Voice v in Voices.Values)
            {
                v.Follow();
            }
        }

        // ---- the microphone ------------------------------------------------------------------------------------------------

        private static void KeepMic()
        {
            string want = VRConfig.VoiceDevice.Value ?? "";
            string[] devices = Devices();
            if (want.Length > 0 && Array.IndexOf(devices, want) < 0)
            {
                want = ""; // (gone since it was chosen: the default one)
            }
            if (_mic != null && want == _device && Microphone.IsRecording(Name(want)))
            {
                return;
            }
            StopMic();
            // (The wait is for the device that failed: a fall back to the default after an unplug, or another one chosen, is tried at once; it
            // waited out the failed one's 5 s; wave 55.)
            if (devices.Length == 0 || Time.unscaledTime < _nextMicTry && want == _failedFor)
            {
                return; // (no microphone: heard, not heard from; or one that failed, tried again in a while)
            }
            try
            {
                string name = Name(want);
                Microphone.GetDeviceCaps(name, out int min, out int max);
                // (16 kHz where the device does it; a device of one fixed rate is recorded at that and brought to 16 kHz here.)
                _micRate = min == 0 && max == 0 ? Rate : Mathf.Clamp(Rate, min, max);
                _mic = Microphone.Start(name, true, 1, _micRate);
                if (_mic != null && _mic.frequency > 0)
                {
                    _micRate = _mic.frequency; // (the rate it records at: a driver that ignored the asked one played voices too fast; voice scout)
                }
                if (_mic == null)
                {
                    Log.WarnOnce("voice-mic-null", "Voice: the microphone gave no recording.");
                    _nextMicTry = Time.unscaledTime + 5f;
                    _failedFor = want;
                    return;
                }
                _device = want;
                _readAt = 0;
                _resampleAt = 0f;
                Pending.Clear();
                Log.Info($"Voice: recording from {(want.Length > 0 ? want : "the default microphone")} at {_micRate} Hz.");
            }
            catch (Exception e)
            {
                Log.WarnOnce("voice-mic", "Voice: the microphone could not be opened: " + e.Message);
                _mic = null;
                _nextMicTry = Time.unscaledTime + 5f; // (as when it gives nothing: tried again every frame before; voice scout)
                _failedFor = want;
            }
        }

        private static string Name(string device) => device.Length > 0 ? device : null;

        private static float _nextMicTry;
        private static string _failedFor; // (the device the wait is for)

        private static void StopMic()
        {
            if (_mic == null)
            {
                return;
            }
            try
            {
                Microphone.End(Name(_device ?? ""));
            }
            catch (Exception)
            {
            }
            UnityEngine.Object.Destroy(_mic);
            _mic = null;
            _device = null;
            Pending.Clear();
        }

        private static void Capture(NetSession session)
        {
            if (_mic == null)
            {
                return;
            }
            int at = Microphone.GetPosition(Name(_device ?? ""));
            int length = _mic.samples;
            int count = at - _readAt;
            if (count < 0)
            {
                count += length;
            }
            if (count <= 0)
            {
                return;
            }
            if (_micBuffer.Length < count)
            {
                _micBuffer = new float[Mathf.NextPowerOfTwo(count)];
            }
            // Only what is new, in at most two pieces (up to the clip's end, and on from its start), each through an array of one
            // fixed size: the whole second was copied each frame before (64 kB).
            int first = Mathf.Min(count, length - _readAt);
            ReadSpan(_readAt, first, 0);
            if (count > first)
            {
                ReadSpan(0, count - first, first);
            }
            _readAt = at;
            float step = _micRate / (float)Rate;
            for (; _resampleAt < count; _resampleAt += step)
            {
                Pending.Add(_micBuffer[(int)_resampleAt]);
            }
            _resampleAt -= count;
            while (Pending.Count >= FrameSamples)
            {
                SendFrame(session);
                Pending.RemoveRange(0, FrameSamples);
            }
        }

        private static readonly float[] Chunk = new float[256];

        /// <summary>count samples of the clip from <paramref name="from"/> into the buffer at <paramref name="to"/>, 256 at a time.</summary>
        private static void ReadSpan(int from, int count, int to)
        {
            int length = _mic.samples;
            for (int done = 0; done < count; done += Chunk.Length)
            {
                int n = Mathf.Min(Chunk.Length, count - done);
                // (GetData fills the whole array: a chunk read near the clip's end wraps round to its start, which is where the next
                // piece goes on anyway; only n of it are kept.)
                _mic.GetData(Chunk, (from + done) % length);
                Array.Copy(Chunk, 0, _micBuffer, to + done, n);
            }
        }

        private static void SendFrame(NetSession session)
        {
            double sum = 0;
            float gain = VRConfig.VoiceMicGain.Value; // (read once a frame, not per sample)
            for (int i = 0; i < FrameSamples; i++)
            {
                float s = Mathf.Clamp(Pending[i] * gain, -1f, 1f);
                sum += s * s;
                FrameIn[i] = (short)(s * 32767f);
            }
            float level = Mathf.Sqrt((float)(sum / FrameSamples));
            if (level >= VRConfig.VoiceGate.Value)
            {
                _openUntil = Time.unscaledTime + HoldOpen;
            }
            if (Time.unscaledTime >= _openUntil)
            {
                return; // (quiet: nothing sent)
            }
            Adpcm.Encode(FrameIn, Packed, out short predictor, out byte index);
            Out.Reset();
            Out.Byte(_seq++);
            Out.UShort((ushort)predictor);
            Out.Byte(index);
            Out.Bytes(Packed, 0, Packed.Length);
            // To each player near enough to hear it (heard to 70 m: sent to 75, and each voice goes through the host to
            // every player otherwise); in the menu, or with his soldier not here, to him all the same.
            Actor me = LocalPlayer.actor;
            // (Our side as our soldier last had it: SideOf reads the other players' soldiers only and gave -1 for ours; review. Recorded before
            // the skips below, so a frame where everyone is far still keeps it.)
            if (me != null)
            {
                _ownSide = me.team;
            }
            int mySide = me != null ? me.team : _ownSide;
            foreach (NetPlayer other in session.Players)
            {
                if (other.Id == session.LocalId)
                {
                    continue;
                }
                NetGame.Remote remote = me != null ? NetGame.RemoteOf(other.Id, 0) : null;
                if (remote != null && remote.Actor != null && (remote.Actor.Position() - me.Position()).sqrMagnitude > HearFor * HearFor)
                {
                    continue;
                }
                // (His side from his word when his soldier is not here yet: skipped then, the voice went to the other side too; review.)
                int hisSide = remote != null && remote.Actor != null ? remote.Actor.team : NetGame.SideOf(other.Id);
                // (Our side from the session when our soldier is not here (the menu, a respawn): skipped then, the voice reached the other side;
                // voice scout, 2026-12-04.)
                if (!VRConfig.VoiceToEnemies.Value && mySide >= 0 && hisSide >= 0 && hisSide != mySide)
                {
                    continue; // (not to the other side: heard from the soldier's head, it gave away where he was; with the name hidden too)
                }
                session.SendTo(other.Id, NetGame.Voice, Out, false);
            }
        }

        // ---- the voices heard ----------------------------------------------------------------------------------------------

        private static readonly Dictionary<byte, Voice> Voices = new Dictionary<byte, Voice>();

        private static readonly Dictionary<byte, float> HeardAt = new Dictionary<byte, float>();

        /// <summary>Players whose voice this PC does not play (the panel's Mute; until they leave).</summary>
        internal static readonly HashSet<byte> Muted = new HashSet<byte>();

        /// <summary>Whether a player's voice came in this last moment (his name tag says so).</summary>
        internal static bool Talking(byte player) => HeardAt.Count > 0 && HeardAt.TryGetValue(player, out float at) && Time.unscaledTime - at < 0.4f;

        internal static void Take(byte sender, ref NetReader r)
        {
            if (!VRConfig.VoiceChat.Value)
            {
                return;
            }
            byte seq = r.Byte();
            short predictor = (short)r.UShort();
            byte index = r.Byte();
            if (r.Remaining < FrameSamples / 2 || index > 88)
            {
                return;
            }
            NetSession session = NetGame.SessionNow;
            if (session == null || session.Player(sender) == null)
            {
                return; // (a late frame from one who left: it made his voice again, never forgotten, for the next to take his number; voice scout)
            }
            if (Muted.Contains(sender))
            {
                return; // (muted by this player: nothing played, no talking tag)
            }
            HeardAt[sender] = Time.unscaledTime; // (only for voice played: with voice chat off or a broken frame the tag said "talking"; scout)
            if (!Voices.TryGetValue(sender, out Voice v))
            {
                v = new Voice(sender);
                Voices[sender] = v;
            }
            v.Add(seq, predictor, index, ref r);
        }

        internal static void Forget(byte player)
        {
            Muted.Remove(player); // (his number may be the next newcomer's)
            if (Voices.TryGetValue(player, out Voice v))
            {
                v.Destroy();
                Voices.Remove(player);
            }
        }

        /// <summary>The session ended: the microphone closed and the voices gone.</summary>
        internal static void Shutdown()
        {
            StopMic();
            Clear();
            // (The side kept from the last session was that session's: the next one hears everyone until a soldier of its own is there, not
            // only the old side's team; round 11 scout.)
            _ownSide = -1;
        }

        internal static void Clear()
        {
            foreach (Voice v in Voices.Values)
            {
                v.Destroy();
            }
            Voices.Clear();
        }

        /// <summary>
        /// One player's voice: a streamed clip that reads from a buffer the frames are decoded into, on a source at his soldier's head.
        /// Playing starts once 60 ms are in (a little cushion for the line's jitter); a gap plays silence and fills again.
        /// </summary>
        private sealed class Voice
        {
            private readonly byte _player;
            private readonly GameObject _go;
            private readonly AudioSource _source;
            private readonly AudioClip _clip;
            private float _gain = 1f; // VoiceVolume, read on the main thread (the audio thread only multiplies by it)
            private readonly float[] _ring = new float[Rate]; // one second
            private int _write, _read, _count;
            private bool _primed;
            private readonly object _lock = new object();
            private readonly short[] _decoded = new short[FrameSamples];
            private readonly byte[] _packed = new byte[FrameSamples / 2];
            private int _lastSeq = -1;
            private float _lastTakenAt = -10f; // (when a frame was last taken: a long gap starts the voice again, wave 55)

            public Voice(byte player)
            {
                _player = player;
                _go = new GameObject("RavenfieldVR Voice " + player);
                UnityEngine.Object.DontDestroyOnLoad(_go);
                _source = _go.AddComponent<AudioSource>();
                _clip = AudioClip.Create("RavenfieldVR Voice", Rate, 1, Rate, true, Read);
                _source.clip = _clip;
                _source.loop = true;
                _source.spatialBlend = 1f;
                _source.minDistance = 2f;
                _source.maxDistance = 70f;
                _source.rolloffMode = AudioRolloffMode.Linear;
                _source.dopplerLevel = 0f;
                _source.volume = 1f;
                _source.Play();
            }

            public void Add(byte seq, short predictor, byte index, ref NetReader r)
            {
                for (int i = 0; i < _packed.Length; i++)
                {
                    _packed[i] = r.Byte();
                }
                // (A frame from before the last one, come late over the unreliable line: dropped, not played out of order.)
                // (And the last one again, the line's duplicate: played twice, 20 ms of the voice doubled; voice scout.)
                int ahead = (byte)(seq - _lastSeq);
                // (After half a second with none taken, any frame starts the voice again: 128 lost in a row made every new one read as old,
                // and the voice stayed out for another 2.5 s until the count came round; wave 55.)
                if (_lastSeq >= 0 && (ahead == 0 || ahead > 128) && Time.unscaledTime - _lastTakenAt < 0.5f)
                {
                    return;
                }
                _lastSeq = seq;
                _lastTakenAt = Time.unscaledTime;
                Adpcm.Decode(_packed, predictor, index, _decoded);
                lock (_lock)
                {
                    // Never more than about 120 ms behind before this frame: a sender's clock a little faster, or a late burst, filled the
                    // second-long ring and every voice stayed a second behind for the rest of the call (voice scout, 2026-12-02).
                    while (_count > FrameSamples * 6)
                    {
                        _read = (_read + 1) % _ring.Length;
                        _count--;
                    }
                    for (int i = 0; i < FrameSamples; i++)
                    {
                        if (_count == _ring.Length)
                        {
                            _read = (_read + 1) % _ring.Length; // (more than a second behind: the oldest goes)
                            _count--;
                        }
                        _ring[_write] = _decoded[i] / 32768f;
                        _write = (_write + 1) % _ring.Length;
                        _count++;
                    }
                }
            }

            /// <summary>The audio thread's read: from the buffer once primed, silence when it runs dry.</summary>
            private void Read(float[] data)
            {
                lock (_lock)
                {
                    if (!_primed && _count >= FrameSamples * 3)
                    {
                        _primed = true;
                    }
                    for (int i = 0; i < data.Length; i++)
                    {
                        if (_primed && _count > 0)
                        {
                            data[i] = Mathf.Clamp(_ring[_read] * _gain, -1f, 1f); // (an AudioSource's volume ends at 1: louder here)
                            _read = (_read + 1) % _ring.Length;
                            _count--;
                        }
                        else
                        {
                            data[i] = 0f;
                            _primed = false;
                        }
                    }
                }
            }

            /// <summary>At his soldier's head in a match, plainly (not placed) where he has none here.</summary>
            public void Follow()
            {
                if (_go == null)
                {
                    return;
                }
                _gain = Mathf.Clamp(VRConfig.VoiceVolume.Value, 0f, 2f);
                NetGame.Remote remote = NetGame.RemoteOf(_player, 0);
                Actor a = remote != null ? remote.Actor : null;
                if (a != null && !a.dead)
                {
                    Transform head = a.animator != null ? a.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                    _go.transform.position = head != null ? head.position : a.Position() + Vector3.up * 1.6f;
                }
                // (Over a third of a second, the first time at once: a friend shot in mid-sentence jumped from far off to right in the ears.)
                float placed = a != null && !a.dead ? 1f : 0f;
                _source.spatialBlend = _followed ? Mathf.MoveTowards(_source.spatialBlend, placed, Time.unscaledDeltaTime * 3f) : placed;
                _followed = true;
            }

            private bool _followed;

            public void Destroy()
            {
                if (_source != null)
                {
                    _source.Stop();
                    _source.clip = null;
                }
                if (_go != null)
                {
                    UnityEngine.Object.Destroy(_go);
                }
                if (_clip != null)
                {
                    UnityEngine.Object.Destroy(_clip); // (a streamed clip per voice: it outlived its object before)
                }
            }
        }
    }
}
