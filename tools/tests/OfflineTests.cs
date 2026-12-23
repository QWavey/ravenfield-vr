using System;
using System.Collections.Generic;
using System.Linq;
using RavenfieldVR.Input;
using RavenfieldVR.Setup;

namespace RavenfieldVR.Tests
{
    /// <summary>
    /// Checks of the code that runs without the game (run-tests.ps1 compiles this with the installer's sources and BindingsWriter):
    /// the installer's path containment, the Steam config reader, the left-handed bindings. The mod's own checks need Ravenfield
    /// (-rfvr-autotest, -rfvr-selftest). Audit, issue #18.
    /// </summary>
    internal static class OfflineTests
    {
        private static int _failed, _passed;

        private static void Check(bool ok, string what)
        {
            if (ok)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL " + what);
            }
        }

        private static int Main(string[] args)
        {
            Installer.RunningCheck = () => false; // (the setup checks work in folders of their own: this PC's game may be running)
            // (args[3]: "setup" or "mod" runs that half, so the suite runs them side by side; both without it.)
            string part = args.Length > 3 ? args[3] : "";
            if (part != "mod")
            {
                InsideTests();
                VdfTests();
                BindingsTests();
                PlayEntryTests();
                LibraryShortcutTests();
                LauncherTests();
                SetupUninstallTests();
                SetupKeepAndRestoreTests();
                SetupRetriedUninstallLoaderTests();
                SetupStoppedUninstallTests();
                SetupInstallTests();
                SetupForeignLoaderTests();
                SetupMovedGameTests();
                SetupBadPayloadTests();
                SetupInterruptedInstallTests();
                GamePathTests();
                SetupMissingLoaderTests();
                VersionCompareTests();
            }
            if (part != "setup")
            {
                ModTests(args);
            }
            Console.WriteLine($"{_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }

        /// <summary>
        /// The mod's own pure logic, through the built RavenfieldVR.dll (args: the game's Managed folder, the DLL): only vector
        /// maths runs here, Unity's native calls (Quaternion.Inverse, LookRotation...) need the game.
        /// </summary>
        private static void ModTests(string[] args)
        {
            if (args.Length < 2 || !System.IO.File.Exists(args[1]) || !System.IO.Directory.Exists(args[0]))
            {
                Console.WriteLine("Mod checks skipped (no built RavenfieldVR.dll, or the game's Managed folder not found)");
                return;
            }
            string managed = args[0], built = System.IO.Path.GetDirectoryName(args[1]), core = args.Length > 2 ? args[2] : managed;
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                string file = new System.Reflection.AssemblyName(e.Name).Name + ".dll";
                foreach (string dir in new[] { built, managed, core })
                {
                    string path = System.IO.Path.Combine(dir, file);
                    if (System.IO.File.Exists(path))
                    {
                        return System.Reflection.Assembly.LoadFrom(path);
                    }
                }
                return null;
            };
            // In methods of their own: Unity's types are resolved when they are compiled, after the handler is in place.
            System.Reflection.Assembly mod = System.Reflection.Assembly.LoadFrom(args[1]);
            SteeringTests(mod);
            GunPhysicsTests(mod);
            WeightSpringTests(mod);
            LandingFeelTests(mod);
            DeadzoneTests(mod);
            ConfigTests(mod);
            JsonTests(mod);
            LensToneTests(mod);
            ScriptKeyRuleTests(mod);
            PoseTests(mod);
            InputParsingTests(mod);
            HandednessTests(mod);
            EventGuardTests(mod);
            PresetTests(mod);
            InstallCheckTests(mod);
            ArmNameTests(mod);
            BlowLabelTests(mod);
            BodyImpactTests(mod);
            KeyNameTests(mod);
            FrameBudgetTests(mod);
            TestHostTests(mod);
            ShellSizeTests(mod);
            PoseToOpenVrTests(mod);
            ShapeFitTests(mod);
            GloveSweepTests(mod);
            HapticPriorityTests(mod);
            VolumeRotationTests(mod);
            NoticeWrapTests(mod);
            ToolClassTests(mod);
            RackPointFileTests(mod);
            RenderScaleHoldTests(mod);
            StaticInitTests(mod);
            SlowedHandTests(mod);
            SteadyGripTests(mod);
            BeltRoundBoxTests(mod);
            BeltRoundEndsTests(mod);
            BeltFuzzTests(mod);
            CoverLeverTests(mod);
            CoverScoreTests(mod);
            CueNameTests(mod);
            SisterMagazineTests(mod);
            BipodNameTests(mod);
            UserListTests(mod);
            StraightOffLineTests(mod);
            HandLoadingBagTests(mod);
            HandPushTests(mod);
            CopyBoxTests(mod);
            BeltRoundTests(mod);
            HolsterEyeTests(mod);
            ShellPortTests(mod);
            AmmoNameTests(mod);
            TinyObjectTests(mod);
            InstancedObjectTests(mod);
            PresetTerrainTests(mod);
            ImageEffectTests(mod);
            RestingBodyTests(mod);
            ReusedFrameTests(mod);
            RackSplitTests(mod);
            WholeReloadNameTests(mod);
            PaceBudgetTests(mod);
            HeadLookTests(mod);
            ExpoTests(mod);
            TurretSwingTests(mod);
            CrankTests(mod);
            CockpitTests(mod);
            VectorSettingTests(mod);
            GunFeelTests(mod);
            ControllerGlyphTests(mod);
            ScriptPointerTests(mod);
            ScriptedModeTests(mod);
            AkimboSizeTests(mod);
            PalmRoomTests(mod);
            AkimboPouchTests(mod);
            PistolPairNameTests(mod);
            LearnedPouchTests(mod);
            TouchTellTests(mod);
            HeartbeatTests(mod);
            FillFeelTests(mod);
            LastRoundsTests(mod);
            PouchTellTests(mod);
            BarrelTickTests(mod);
        }

        /// <summary>
        /// Barrel ticks (HeldWeapon.BarrelShot/BarrelCool/BarrelTickDue, 2026-12-08): shots warm it up to one, it cools to nothing, a cool
        /// gun never ticks, a hot one ticks sooner than a warm one, an overheated one fast and hard.
        /// </summary>
        private static void BarrelTickTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.HeldWeapon");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var shot = t?.GetMethod("BarrelShot", flags);
            var cool = t?.GetMethod("BarrelCool", flags);
            var due = t?.GetMethod("BarrelTickDue", flags);
            Check(shot != null && cool != null && due != null, "Barrel ticks: the three helpers found");
            if (shot == null || cool == null || due == null)
            {
                return;
            }
            float w = 0f;
            for (int i = 0; i < 20; i++)
            {
                w = (float)shot.Invoke(null, new object[] { w });
            }
            Check(w == 1f, "Barrel ticks: a long burst warms it to the full, no further");
            Check((float)cool.Invoke(null, new object[] { 1f, 60f }) == 0f, "Barrel ticks: a minute later it is cold");
            bool Due(float warmth, float since, bool over) => (bool)due.Invoke(null, new object[] { warmth, since, over, 0f });
            Check(!Due(0.2f, 5f, false), "Barrel ticks: a cool gun never ticks");
            Check(Due(1f, 0.35f, false) && !Due(0.5f, 0.35f, false), "Barrel ticks: a hot gun ticks sooner than a warm one");
            Check(Due(0f, 0.25f, true), "Barrel ticks: an overheated gun ticks fast whatever its warmth");
        }

        /// <summary>
        /// The pouch counts by touch (PouchDisplay.PouchTell, 2026-12-08): a tap a full magazine up to four, a softer one for a part one,
        /// the plain tick for a reserve without end.
        /// </summary>
        private static void PouchTellTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.PouchDisplay");
            var m = t != null ? t.GetMethod("PouchTell", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            Check(m != null, "Pouch tell: PouchDisplay.PouchTell found");
            if (m == null)
            {
                return;
            }
            object[] Call(int spare, int cap)
            {
                var a = new object[] { spare, cap, false };
                a = new object[] { m.Invoke(null, a), a[2] };
                return a;
            }
            Check((int)Call(25, 10)[0] == 2 && (bool)Call(25, 10)[1], "Pouch tell: 25 of 10 a magazine, two taps and a part one");
            Check((int)Call(0, 10)[0] == 0 && !(bool)Call(0, 10)[1], "Pouch tell: none left, no taps (the dull thud)");
            Check((int)Call(-1, 10)[0] == -1, "Pouch tell: a reserve without end, the plain tick");
            Check((int)Call(40, 10)[0] == 4 && !(bool)Call(40, 10)[1], "Pouch tell: four full, four taps");
            Check((int)Call(90, 10)[0] == 4 && !(bool)Call(90, 10)[1], "Pouch tell: more than four full, four taps and no part one");
            Check((int)Call(5, 10)[0] == 0 && (bool)Call(5, 10)[1], "Pouch tell: only a part one");
        }

        /// <summary>
        /// Every gun by its own weight (GunPhysics, 2026-12-22): the formulas go through the kinds tuned in the headset, a heavier gun kicks
        /// and swings less, and every row of the generated table is a gun that could exist.
        /// </summary>
        private static void GunPhysicsTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags S = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            Type t = mod.GetType("RavenfieldVR.Weapons.GunPhysics"), dev = mod.GetType("RavenfieldVR.Weapons.MuzzleDevice"), spec = mod.GetType("RavenfieldVR.Weapons.GunSpec");
            Check(t != null && dev != null && spec != null, "Gun physics: found");
            if (t == null || dev == null || spec == null)
            {
                return;
            }
            object none = Enum.Parse(dev, "None"), brake = Enum.Parse(dev, "Brake"), can = Enum.Parse(dev, "Suppressor"), comp = Enum.Parse(dev, "Compensator");
            System.Reflection.MethodInfo feelM = t.GetMethod("Feel", S), kickM = t.GetMethod("Kick", S), climbM = t.GetMethod("Climb", S), blendM = t.GetMethod("Blend", S), guessM = t.GetMethod("Guess", S), shareM = t.GetMethod("WeightShare", S);
            Func<float, float, bool, string, float> feel = (mass, balance, pistol, field) =>
            {
                object h = feelM.Invoke(null, new object[] { mass, balance, pistol });
                return (float)h.GetType().GetField(field).GetValue(h);
            };
            Func<float, float, bool, object, float> kick = (push, mass, pistol, device) => (float)kickM.Invoke(null, new[] { push, mass, pistol, device });
            Func<float, float, float, bool> near = (a, b, tolerance) => Math.Abs(a - b) <= tolerance;
            // The kinds' numbers as tuned: one hand, droop, trail, lag, dip.
            Check(near(feel(3.9f, 0.11f, false, "OneHand"), 1.9f, 0.01f) && near(feel(3.9f, 0.11f, false, "Sag"), 5f, 0.01f) && near(feel(3.9f, 0.11f, false, "Follow"), 14f, 0.01f)
                  && near(feel(3.9f, 0.11f, false, "Omega"), 20f, 0.01f) && near(feel(3.9f, 0.11f, false, "Lever"), 0.35f, 0.01f), "Gun physics: an M4-size rifle handles as the rifles did");
            Check(near(feel(10f, 0.17f, false, "OneHand"), 2.6f, 0.2f) && near(feel(10f, 0.17f, false, "Sag"), 11f, 1.5f) && near(feel(10f, 0.17f, false, "Follow"), 7f, 1.5f)
                  && near(feel(10f, 0.17f, false, "Omega"), 11f, 2f) && near(feel(10f, 0.17f, false, "Lever"), 0.7f, 0.12f), "Gun physics: a 10 kg machine gun handles as the machine guns did");
            Check(near(feel(2.6f, 0.05f, false, "OneHand"), 1.5f, 0.1f) && near(feel(2.6f, 0.05f, false, "Sag"), 3f, 0.4f) && near(feel(2.6f, 0.05f, false, "Follow"), 22f, 2.5f)
                  && near(feel(2.6f, 0.05f, false, "Omega"), 26f, 2.5f), "Gun physics: a submachine gun handles as they did");
            Check(near(feel(1.15f, 0.03f, true, "OneHand"), 1.15f, 0.01f) && feel(1.15f, 0.03f, true, "Sag") == 0f && feel(1.15f, 0.03f, true, "Omega") == 0f && near(feel(1.15f, 0.03f, true, "Follow"), 60f, 0.01f),
                  "Gun physics: a 9 mm pistol stays snappy");
            Check(feel(2.2f, 0.05f, true, "Omega") > 25f && feel(2.2f, 0.05f, true, "Lever") > 0f, "Gun physics: a two-kilogram revolver has a trace of weight");
            // The kick, against the kinds' floors.
            Check(near(kick(6.3f, 3.9f, false, none), 0.9f, 0.01f) && near(kick(3.05f, 1.15f, true, none), 1f, 0.01f), "Gun physics: 5.56 in a rifle kicks 0.9, 9 mm in a pistol 1");
            Check(near(kick(14f, 3.6f, false, none), 1.75f, 0.2f) && near(kick(12.4f, 6f, false, none), 1.3f, 0.15f) && near(kick(6.3f, 9f, false, none), 0.65f, 0.08f),
                  "Gun physics: 12 gauge, a .308 bolt rifle and a 5.56 machine gun near their kinds' kick");
            Check(kick(0.9f, 0.9f, true, none) < 0.55f && kick(10f, 2.1f, true, none) > 1.8f, "Gun physics: a .22 taps, a .50 slams");
            Check(kick(12f, 5f, false, brake) < kick(12f, 5f, false, can) && kick(12f, 5f, false, can) < kick(12f, 5f, false, none), "Gun physics: a brake takes most, a suppressor a little");
            Func<float, float, float, bool, object, float> climb = (bore, length, balance, pistol, device) => (float)climbM.Invoke(null, new[] { bore, length, balance, pistol, device });
            Check(near(climb(0.06f, 0.85f, 0.11f, false, none), 1f, 0.01f) && near(climb(0.035f, 0.217f, 0.03f, true, none), 1f, 0.01f), "Gun physics: the usual rifle and pistol climb as their kinds do");
            Check(climb(0.06f, 1.05f, 0.15f, false, can) < 0.95f && climb(0.06f, 0.85f, 0.11f, false, comp) < 0.85f && climb(0.06f, 0.6f, 0.03f, false, none) > 1.05f,
                  "Gun physics: weight at the muzzle and a compensator hold it down, a short gun flips more");
            Check(climb(0.06f, 0.85f, 0.11f, false, can) < 0.92f * climb(0.06f, 0.85f, 0.11f, false, none) && climb(0.035f, 0.217f, 0.03f, true, can) < 0.92f, "Gun physics: a suppressed gun flips less than the same one without");
            Func<float, float, float, float> blend = (real, game, sure) => (float)blendM.Invoke(null, new object[] { real, game, sure });
            Check(blend(1f, 0f, 0.8f) > 0.9f && blend(1f, 9f, 0.8f) < 1.2f && blend(1f, 9f, 0.3f) > blend(1f, 9f, 0.8f), "Gun physics: the real kick leads, less where the gun is unsure");
            // A gun the table lacks: no step between the kinds, heavier as it is longer.
            float last = 0f;
            bool rising = true;
            for (float l = 0.12f; l <= 1.1f; l += 0.01f)
            {
                object[] a = { l, false, false, 0f, 0f };
                guessM.Invoke(null, a);
                rising &= (float)a[3] >= last && (last == 0f || (float)a[3] - last < 0.12f);
                last = (float)a[3];
            }
            Check(rising, "Gun physics: a guessed weight grows smoothly with length");
            object belt = Activator.CreateInstance(spec, 7.5f, 0.6f, 3f, 6.3f, 1f, 0.06f, 0.17f, none, 0.8f, "5.56x45");
            Func<bool, float, float> share = (magIn, full) => (float)shareM.Invoke(null, new[] { belt, magIn, full });
            Check(near(share(true, 1f), 1f, 0.001f) && near(share(true, 0f), 8.1f / 10.5f, 0.001f) && near(share(false, 0f), 7.5f / 10.5f, 0.001f), "Gun physics: the gun lightens as the belt goes and with it out");
            // The table: every row a gun that could exist, and one the hand is not surprised by.
            var table = (System.Collections.IDictionary)t.GetField("Specs", S).GetValue(null);
            Func<object, string, float> of = (row, field) => (float)spec.GetField(field).GetValue(row);
            var bad = new System.Collections.Generic.List<string>();
            foreach (System.Collections.DictionaryEntry e in table)
            {
                float gun = of(e.Value, "Gun"), empty = of(e.Value, "MagEmpty"), full = of(e.Value, "MagFull"), push = of(e.Value, "Impulse"), length = of(e.Value, "Length"),
                      bore = of(e.Value, "Bore"), balance = of(e.Value, "Balance"), sure = of(e.Value, "Sure");
                if (!(gun > 0.3f && gun < 26f && empty >= 0f && full >= empty && full < 13f && push >= 0f && push < 90f && length > 0.1f && length < 2.6f && bore > 0.01f && bore < 0.2f
                      && balance > 0f && balance < 0.4f && sure >= 0f && sure <= 1f))
                {
                    bad.Add($"{e.Key}: {gun} kg, mag {empty}/{full}, {push} Ns, {length} m, bore {bore}, balance {balance}");
                }
            }
            foreach (string b in bad)
            {
                Console.WriteLine("  " + b);
            }
            Check(table.Count > 100 && bad.Count == 0, $"Gun physics: all {table.Count} guns of the table plausible");
            System.Reflection.MethodInfo thump = t.GetMethod("ThumpHertz", S);
            Func<float, bool, float> hertz = (push, pistol) => (float)thump.Invoke(null, new object[] { push, pistol });
            Check(near(hertz(6.3f, false), 180f, 0.1f) && near(hertz(3.05f, true), 180f, 0.1f) && hertz(14f, false) < 150f && hertz(60f, false) < 100f && hertz(0.9f, true) > 220f && hertz(0f, false) == 180f,
                  "Gun physics: a small round snaps, a big one thuds");
            Func<string, object[], float> call = (name, a) => (float)t.GetMethod(name, S).Invoke(null, a);
            Check(near(call("Return", new object[] { 3.9f, false }), 1f, 0.001f) && near(call("Return", new object[] { 1.15f, true }), 1f, 0.001f)
                  && call("Return", new object[] { 10f, false }) < 0.75f && call("Return", new object[] { 2.2f, false }) > 1.1f, "Gun physics: a heavy gun swings back slowly, a light one at once");
            Check(near(call("Blow", new object[] { 3.9f }), 1f, 0.001f) && call("Blow", new object[] { 1.1f }) < 0.6f && call("Blow", new object[] { 10f }) > 1.5f, "Gun physics: a machine gun's butt strikes hardest");
            Check(near(call("Draw", new object[] { 3.05f, true }), 1f, 0.001f) && call("Draw", new object[] { 1.2f, true }) < 0.75f && call("Draw", new object[] { 13f, false }) > 1.25f && call("Draw", new object[] { 0f, true }) == 1f,
                  "Gun physics: a .32's slide is soft, a machine gun's handle stiff");
            System.Reflection.MethodInfo shouldered = t.GetMethod("Shouldered", S);
            Func<string, bool> tube = key => (bool)shouldered.Invoke(null, new object[] { key });
            Check(tube("SCALPEL#Javelin") && tube("HYDRA#Hydra") && tube("RPG-7#RPG7") && !tube("THUMPER#Thumper") && !tube("PATRIOT GL#AR-15 Nade Launcher/0/8") && !tube("no such gun") && !tube(null),
                  "Gun physics: a Javelin and an RPG are shoulder launchers, a grenade launcher is not");
            // The cartridges: each a case that can be turned (its rings go outwards along it), a round longer and heavier than its case, and
            // every name the table gives one of them.
            Type list = mod.GetType("RavenfieldVR.Weapons.Cartridges"), cartridge = mod.GetType("RavenfieldVR.Weapons.Cartridge");
            var all = (Array)list.GetField("All", S).GetValue(null);
            System.Reflection.MethodInfo index = list.GetMethod("IndexOf", S);
            int wrong = 0, unnamed = 0, named = 0;
            for (int i = 0; i < all.Length; i++)
            {
                object c = all.GetValue(i);
                Func<string, float> f = field => (float)cartridge.GetField(field).GetValue(c);
                bool ok = f("Overall") > f("Case") + 0.002f && f("RoundMass") > f("CaseMass") * 1.3f && f("CaseMass") > 0.0004f && f("Bullet") <= f("Neck") + 0.0001f && f("Neck") <= f("Body") + 0.0001f
                          && (int)index.Invoke(null, new[] { cartridge.GetField("Name").GetValue(c) }) == i;
                foreach (string part in new[] { "Outline", "BulletOutline" })
                {
                    object[] rings = { null, null };
                    cartridge.GetMethod(part).Invoke(c, rings);
                    var z = (float[])rings[0];
                    var r = (float[])rings[1];
                    ok &= z.Length == r.Length && z.Length > 3;
                    for (int k = 1; k < z.Length; k++)
                    {
                        ok &= z[k] >= z[k - 1] && r[k] >= 0f && r[k] < 0.012f;
                    }
                }
                if (!ok)
                {
                    wrong++;
                    Console.WriteLine("  cartridge " + cartridge.GetField("Name").GetValue(c));
                }
            }
            foreach (System.Collections.DictionaryEntry e in table)
            {
                var round = (string)spec.GetField("Round").GetValue(e.Value);
                named += round != "" ? 1 : 0;
                unnamed += round != "" && (int)index.Invoke(null, new object[] { round }) < 0 ? 1 : 0;
            }
            Check(wrong == 0, $"Cartridges: all {all.Length} can be drawn");
            Check(unnamed == 0 && named > 150, $"Cartridges: the {named} guns with a named round name one that exists");
        }

        /// <summary>A landing is felt from a jump on, harder and lower the faster it is, never beyond what a hand gets.</summary>
        private static void LandingFeelTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo pulse = mod.GetType("RavenfieldVR.Rig.LandingFeel")?.GetMethod("Pulse", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Check(pulse != null, "Landing: found");
            if (pulse == null)
            {
                return;
            }
            Func<float, UnityEngine.Vector3> at = speed => (UnityEngine.Vector3)pulse.Invoke(null, new object[] { speed });
            UnityEngine.Vector3 step = at(1.5f), jump = at(5f), roof = at(9f), far = at(40f);
            Check(step.z == 0f && at(float.NaN).z == 0f && jump.z > 0.2f && roof.z > jump.z && far.z >= roof.z && far.z <= 1f && far.x < 0.15f && roof.y < jump.y,
                  "Landing: a step is not felt, a jump lightly, a roof hard");
        }

        /// <summary>A held gun's lag (WeightSpring): still in a steady hand, behind a quick one, back within a second, the same at 45 and 120 Hz.</summary>
        private static void WeightSpringTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.WeightSpring");
            Check(t != null, "Weight spring: found");
            if (t == null)
            {
                return;
            }
            // A hand swept up at 2 m/s within 0.1 s, held at that speed, stopped within 0.1 s: the most the gun was behind it and the most its
            // muzzle dipped, and what was left a second after.
            Func<float, float, UnityEngine.Vector4> lift = (hz, omega) =>
            {
                object spring = Activator.CreateInstance(t, true);
                System.Reflection.MethodInfo step = t.GetMethod("Step");
                float most = 0f, dip = 0f, steady = 0f, dt = 1f / hz, now = 10f;
                for (float at = -0.3f; at < 1.6f; at += dt, now += dt)
                {
                    float v = at < 0f ? 0f : at < 0.1f ? 20f * at : at < 0.3f ? 2f : at < 0.4f ? 2f - 20f * (at - 0.3f) : 0f;
                    step.Invoke(spring, new object[] { new UnityEngine.Vector3(0f, v, 0f), now, dt, omega, 0.55f, 0.35f });
                    float off = ((UnityEngine.Vector3)t.GetProperty("Offset").GetValue(spring)).y, pitch = (float)t.GetProperty("Pitch").GetValue(spring);
                    most = Math.Max(most, -off);
                    dip = Math.Max(dip, pitch);
                    steady = at < 0f ? Math.Max(steady, Math.Abs(off)) : steady;
                }
                return new UnityEngine.Vector4(most, dip, steady, Math.Abs(((UnityEngine.Vector3)t.GetProperty("Offset").GetValue(spring)).y));
            };
            UnityEngine.Vector4 rifle = lift(90f, 20f), slow = lift(45f, 20f), fast = lift(120f, 20f), heavy = lift(90f, 11f);
            Check(rifle.z == 0f && rifle.w < 0.0005f, "Weight spring: in a steady hand, and back in it a second after a lift");
            Check(rifle.x > 0.01f && rifle.x < 0.06f && rifle.y > 1f && rifle.y < 10f, $"Weight spring: a rifle comes {rifle.x * 100f:0.0} cm behind a quick lift and dips {rifle.y:0.0} degrees");
            Check(heavy.x > rifle.x * 1.3f, "Weight spring: a machine gun lags more");
            Check(Math.Abs(slow.x - fast.x) < 0.2f * fast.x, $"Weight spring: about the same at 45 Hz ({slow.x * 100f:0.0} cm) and 120 Hz ({fast.x * 100f:0.0} cm)");
        }

        /// <summary>
        /// The last-rounds tell (HeldWeapon.LastRounds, 2026-12-08): full strength above 30% of the magazine, thinner below, a second tap at one
        /// round left, nothing for a gun of under five rounds.
        /// </summary>
        private static void LastRoundsTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.HeldWeapon");
            var m = t != null ? t.GetMethod("LastRounds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            Check(m != null, "Last rounds: HeldWeapon.LastRounds found");
            if (m == null)
            {
                return;
            }
            object[] Call(int left, int cap)
            {
                var a = new object[] { left, cap, 0f, false };
                m.Invoke(null, a);
                return a;
            }
            Check((float)Call(20, 30)[2] == 1f && !(bool)Call(20, 30)[3], "Last rounds: two thirds left, full strength, no tap");
            Check((float)Call(3, 30)[2] < 0.8f, "Last rounds: three of thirty left, thinner");
            Check((bool)Call(1, 30)[3] && !(bool)Call(2, 30)[3], "Last rounds: the tap at one round left only");
            Check((float)Call(1, 4)[2] == 1f && !(bool)Call(1, 4)[3], "Last rounds: a gun of four rounds is left alone");
        }

        /// <summary>
        /// Feel the fill (MagazineProp.FillFeel, 2026-12-08): a fuller magazine is felt longer, lower and stronger; out of range or NaN is clamped.
        /// </summary>
        private static void FillFeelTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.MagazineProp");
            var feel = t != null ? t.GetMethod("FillFeel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            Check(feel != null, "Feel the fill: MagazineProp.FillFeel found");
            if (feel == null)
            {
                return;
            }
            float[] Feel(float fill)
            {
                var args = new object[] { fill, 0f, 0f, 0f };
                feel.Invoke(null, args);
                return new[] { (float)args[1], (float)args[2], (float)args[3] };
            }
            float[] empty = Feel(0f), half = Feel(0.5f), full = Feel(1f);
            Check(empty[0] < half[0] && half[0] < full[0], "Feel the fill: a fuller magazine is felt longer");
            Check(empty[1] > half[1] && half[1] > full[1], "Feel the fill: a fuller magazine is felt lower");
            Check(empty[2] < half[2] && half[2] < full[2], "Feel the fill: a fuller magazine is felt stronger");
            float[] over = Feel(3f), nan = Feel(float.NaN);
            Check(over[0] == full[0] && nan[0] == empty[0], "Feel the fill: past full is full, NaN is empty");
        }

        /// <summary>
        /// The pouch that learns the reach (BodyZones.LearnStep, 2026-12-08): a squeeze just past the rim moves it part of the way there,
        /// one inside or far past teaches nothing, and the shift never passes its bound.
        /// </summary>
        private static void LearnedPouchTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.BodyZones");
            var step = t != null ? t.GetMethod("LearnStep", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            Check(step != null, "Learned pouch: BodyZones.LearnStep found");
            if (step == null)
            {
                return;
            }
            UnityEngine.Vector3 Step(UnityEngine.Vector3 shift, UnityEngine.Vector3 miss) => (UnityEngine.Vector3)step.Invoke(null, new object[] { shift, miss, 0.17f });
            var zero = new UnityEngine.Vector3(0f, 0f, 0f);
            Check(Step(zero, new UnityEngine.Vector3(0.1f, 0f, 0f)).sqrMagnitude == 0f, "Learned pouch: a squeeze inside teaches nothing");
            Check(Step(zero, new UnityEngine.Vector3(0.4f, 0f, 0f)).sqrMagnitude == 0f, "Learned pouch: a squeeze far past teaches nothing");
            UnityEngine.Vector3 one = Step(zero, new UnityEngine.Vector3(0.22f, 0f, 0f));
            Check(Math.Abs(one.x - 0.3f * (0.22f - 0.136f)) < 1e-4f && Math.Abs(one.y) < 1e-6f && Math.Abs(one.z) < 1e-6f,
                $"Learned pouch: one miss 5 cm past the rim moves it 2.5 cm toward it (got {one.x:0.0000})");
            UnityEngine.Vector3 many = zero;
            for (int i = 0; i < 40; i++)
            {
                many = Step(many, new UnityEngine.Vector3(0f, -0.25f, 0f));
            }
            Check(many.magnitude <= 0.0801f && many.y < -0.07f, $"Learned pouch: many misses move it no more than 8 cm (got {many.magnitude:0.000})");
            Check(Step(zero, new UnityEngine.Vector3(float.NaN, 0f, 0f)).sqrMagnitude == 0f, "Learned pouch: a NaN squeeze teaches nothing");
            var with = t.GetMethod("WithEntry", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(with != null, "Learned pouch: BodyZones.WithEntry found");
            if (with != null)
            {
                string both = (string)with.Invoke(null, new object[] { "OffHandHip:0.010,0.000,0.000", "Chest", new UnityEngine.Vector3(0f, 0.02f, 0f) });
                Check(both.Contains("Chest:0.000,0.020,0.000") && both.Contains("OffHandHip:0.010,0.000,0.000"),
                    $"Learned pouch: another place's shift is kept when one learns (got '{both}')");
                string again = (string)with.Invoke(null, new object[] { both, "OffHandHip", new UnityEngine.Vector3(0.03f, 0f, 0f) });
                Check(again.Contains("OffHandHip:0.030,0.000,0.000") && !again.Contains("OffHandHip:0.010") && again.Contains("Chest:0.000,0.020,0.000"),
                    $"Learned pouch: a place's own entry is replaced, not added twice (got '{again}')");
            }
            // (Holsters learn the reach the same way: one entry a spot and layout, read back by ReadEntry; 485.10.)
            var read = t.GetMethod("ReadEntry", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(read != null, "Learned holsters: BodyZones.ReadEntry found");
            if (read != null)
            {
                UnityEngine.Vector3 Read(string text, string place) => (UnityEngine.Vector3)read.Invoke(null, new object[] { text, place });
                string saved = "S.HandgunDominant:0.020,-0.010,0.000;C.HandgunDominant:0.000,0.030,0.000;OffHandHip:0.010,0.000,0.000";
                UnityEngine.Vector3 standard = Read(saved, "S.HandgunDominant"), classic = Read(saved, "C.HandgunDominant");
                Check(Math.Abs(standard.x - 0.02f) < 1e-5f && Math.Abs(standard.y + 0.01f) < 1e-5f, $"Learned holsters: a spot's shift read by its layout (got {standard})");
                Check(Math.Abs(classic.y - 0.03f) < 1e-5f && Math.Abs(classic.x) < 1e-6f, "Learned holsters: the other layout's own shift is apart");
                Check(Read(saved, "S.BackDominant").sqrMagnitude == 0f && Read(null, "S.Gear").sqrMagnitude == 0f, "Learned holsters: no entry, no shift");
                Check(Read("S.Gear:1,1,1", "S.Gear").magnitude <= 0.0801f, "Learned holsters: a hand-typed huge shift kept within 8 cm");
                Check(Read("S.Gear:x,1,1;S.Gear2:NaN,0,0", "S.Gear").sqrMagnitude == 0f && Read("S.Gear:NaN,0,0", "S.Gear").sqrMagnitude == 0f,
                    "Learned holsters: an entry that does not read is no shift");
            }
        }

        /// <summary>
        /// The pulses that tell something, on Touch (VRInput.TouchStrength / TouchLength, wave 54): spread above the floor (0.35, 45 ms), so a
        /// soft one stays softer and a short one shorter than the strong and long ones; a NaN or a negative reads as the softest.
        /// </summary>
        private static void TouchTellTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Input.VRInput");
            var strength = t != null ? t.GetMethod("TouchStrength", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            var length = t != null ? t.GetMethod("TouchLength", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            Check(strength != null && length != null, "Touch tell: VRInput.TouchStrength and TouchLength found");
            if (strength == null || length == null)
            {
                return;
            }
            float S(float a) => (float)strength.Invoke(null, new object[] { a });
            float L(float s) => (float)length.Invoke(null, new object[] { s });
            Check(Math.Abs(S(0f) - 0.35f) < 1e-5f && Math.Abs(S(1f) - 1f) < 1e-5f, "Touch tell: 0 to 1 spread over the floor to full");
            Check(S(0.16f) < S(0.3f) && S(0.3f) - S(0.16f) > 0.08f, $"Touch tell: the pouch's part tap stays softer than a full one ({S(0.16f):0.00} < {S(0.3f):0.00})");
            Check(S(0.15f) < S(0.6f) && S(float.NaN) == 0.35f && S(-1f) == 0.35f && S(3f) == 1f, "Touch tell: in order, a NaN or out of range clamped");
            Check(L(0.02f) < L(0.08f) && L(0f) >= 0.045f && L(-1f) == 0.045f, "Touch tell: lengths past the 45 ms floor keep their order");
        }

        /// <summary>The heartbeat in the hand (DamageFeedback.BeatCrossed, wave 54): each peak felt once a beat, a wrap past 1 too.</summary>
        private static void HeartbeatTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Rig.DamageFeedback");
            var crossed = t != null ? t.GetMethod("BeatCrossed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            Check(crossed != null, "Heartbeat: DamageFeedback.BeatCrossed found");
            if (crossed == null)
            {
                return;
            }
            bool C(float a, float b, float p) => (bool)crossed.Invoke(null, new object[] { a, b, p });
            Check(C(0.05f, 0.1f, 0.08f) && !C(0.1f, 0.2f, 0.08f) && !C(0.02f, 0.05f, 0.08f), "Heartbeat: the lub's peak felt once, as the phase passes it");
            Check(C(0.95f, 0.1f, 0.08f) && !C(0.95f, 0.05f, 0.08f) && !C(0.95f, 0.02f, 0.5f) && C(0.9f, 0.02f, 0.95f),
                "Heartbeat: a wrap past 1 still passes the peaks it went by");
            Check(!C(0.4f, 0.4f, 0.3f) && !C(0.08f, 0.08f, 0.08f), "Heartbeat: no move (a pause), no beat");
            // (Near misses felt, 485.20: sharper the nearer, a floor past 6 m, nothing for a NaN.)
            var flyby = t.GetMethod("FlybyStrength", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(flyby != null, "Near miss: DamageFeedback.FlybyStrength found");
            if (flyby != null)
            {
                float F(float d) => (float)flyby.Invoke(null, new object[] { d });
                Check(F(0.5f) > F(3f) && F(3f) > F(6f) && Math.Abs(F(6f) - F(15f)) < 1e-6f && Math.Abs(F(0f) - 0.45f) < 1e-5f,
                    $"Near miss: sharper the nearer, the same past 6 m (got {F(0.5f):0.00}, {F(3f):0.00}, {F(6f):0.00})");
                Check(F(float.NaN) == 0f, "Near miss: a NaN pass is nothing");
            }
        }

        /// <summary>
        /// A pair of pistols by its name (AkimboPair.PistolPairName, wave 46): never taken as one second weapon in the free hand. "akimbo" and
        /// "dual" at a word's start are pairs; "individual" and a double-barrelled gun are not.
        /// </summary>
        private static void PistolPairNameTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.AkimboPair");
            var f = t != null ? t.GetField("PistolPairName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) : null;
            Check(f != null, "Pistol pair name: AkimboPair.PistolPairName found");
            if (f == null)
            {
                return;
            }
            var re = (System.Text.RegularExpressions.Regex)f.GetValue(null);
            Check(re.IsMatch("Beretta Akimbo"), "Pistol pair name: 'Beretta Akimbo' is a pair");
            Check(re.IsMatch("P220 G AKIMBO"), "Pistol pair name: 'P220 G AKIMBO' is a pair");
            Check(re.IsMatch("Dual Berettas") && re.IsMatch("DualElites"), "Pistol pair name: 'Dual Berettas' and 'DualElites' are pairs");
            Check(!re.IsMatch("Individual Carbine"), "Pistol pair name: 'Individual Carbine' is not a pair");
            Check(!re.IsMatch("Double Barrel"), "Pistol pair name: a double barrel is not a pair of pistols");
        }

        /// <summary>
        /// The akimbo second pistol's well counts its rounds of the endless pouch (AkimboAmmo.PouchLeft, wave 41): fed first, none left once
        /// as many were fed, and a refill is not a feed. Without it they went out of the well as reserve, without end.
        /// </summary>
        private static void AkimboPouchTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.AkimboAmmo");
            Check(t != null, "Akimbo pouch: AkimboAmmo found");
            if (t == null)
            {
                return;
            }
            object a = Activator.CreateInstance(t, 15);
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            void Set(string field, int v) => t.GetField(field, flags).SetValue(a, v);
            int Left() => (int)t.GetProperty("PouchLeft", flags).GetValue(a);
            int Field(string field) => (int)t.GetField(field, flags).GetValue(a);
            Set("MagRounds", 10);
            Set("PouchAtSeat", 4);
            Set("RoundsAtSeat", 10);
            Check(Left() == 4, "Akimbo pouch: seated with 4 of the pouch's, all 4 left");
            Set("MagRounds", 8);
            Check(Left() == 2, "Akimbo pouch: 2 fed, 2 of the pouch's left (fed first)");
            Set("MagRounds", 5);
            Check(Left() == 0, "Akimbo pouch: 5 fed, none left");
            t.GetMethod("Refill", flags).Invoke(a, new object[] { 3, false });
            // (Refill also chambers one when the chamber is empty: 5 + 3 - 1 = 7 in the magazine, that one a feed of a refilled round.)
            Check(Field("MagRounds") == 7 && Left() == 0, "Akimbo pouch: a refill is not a feed and makes no pouch rounds");
            t.GetMethod("Set", flags).Invoke(a, new object[] { 12 });
            Check(Left() == 0, "Akimbo pouch: a spawn's loading has none");
        }

        /// <summary>
        /// A handful of rounds in one hand (HandLoading.PalmRoom, 2026-12-05): a pistol's or a rifle's 4 behind the one in the fingers, a
        /// shotgun shell's 2, never none, never past 4.
        /// </summary>
        private static void PalmRoomTests(System.Reflection.Assembly mod)
        {
            Type loading = mod.GetType("RavenfieldVR.Weapons.HandLoading");
            System.Reflection.MethodInfo room = loading?.GetMethod("PalmRoom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(room != null, "Palm: PalmRoom found");
            if (room == null)
            {
                return;
            }
            int R(float radius) => (int)room.Invoke(null, new object[] { radius });
            Check(R(0.0048f) == 4, "Palm: 9 mm rounds, 4 behind the one in the fingers");
            Check(R(0.0056f) == 3, "Palm: 7.62x39 rounds, 3 (13 mm each across the 5 cm)");
            Check(R(0.0105f) == 2, "Palm: 12 gauge shells, 2");
            Check(R(0.05f) == 1, "Palm: something huge still palms one");
            Check(R(0f) == 4, "Palm: a size of nothing is capped at 4");
        }

        /// <summary>
        /// Akimbo pairs (Tasks 455): two copies of one pistol are told by their overall size, not axis by axis. The P220 akimbos' left
        /// pistol carries a magazine piece the right has not (3.2 against 8.7 cm across) and the pair was refused; a rifle with an
        /// under-barrel launcher, or a pistol beside a rifle, still is not a pair.
        /// </summary>
        private static void AkimboSizeTests(System.Reflection.Assembly mod)
        {
            Type pair = mod.GetType("RavenfieldVR.Weapons.AkimboPair");
            System.Reflection.MethodInfo two = pair?.GetMethod("TwoCopies", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(two != null, "Akimbo: TwoCopies found");
            if (two == null)
            {
                return;
            }
            bool T(float ax, float ay, float az, float bx, float by, float bz) =>
                (bool)two.Invoke(null, new object[] { new UnityEngine.Vector3(ax, ay, az), new UnityEngine.Vector3(bx, by, bz) });
            Check(T(0.032f, 0.224f, 0.144f, 0.087f, 0.224f, 0.16f), "Akimbo: the P220 akimbos' two pistols are a pair (the left one's extra magazine piece)");
            Check(T(0.041f, 0.275f, 0.2f, 0.058f, 0.275f, 0.168f), "Akimbo: the Berettas' two pistols are a pair");
            Check(!T(0.06f, 0.85f, 0.2f, 0.06f, 0.3f, 0.08f), "Akimbo: a rifle and its under-barrel launcher are not");
            Check(!T(0.04f, 0.22f, 0.14f, 0.07f, 0.9f, 0.25f), "Akimbo: a pistol and a rifle are not");
        }

        /// <summary>The place in a weapon script's list of fire modes (ScriptedModes): where it begins, and set right by what the gun does.</summary>
        private static void ScriptedModeTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.ScriptedModes");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo start = t?.GetMethod("Start", flags), agree = t?.GetMethod("Agree", flags);
            Check(start != null && agree != null, "Scripted modes: Start and Agree found");
            if (start == null || agree == null)
            {
                return;
            }
            var three = new[] { "AUTO", "BURST", "SEMI" };
            var two = new[] { "SEMI", "AUTO" };
            Check((int)start.Invoke(null, new object[] { three, true }) == 0 && (int)start.Invoke(null, new object[] { two, true }) == 1 && (int)start.Invoke(null, new object[] { two, false }) == 0,
                  "Scripted modes: an automatic gun begins at AUTO, another at its first other mode");
            Check((int)agree.Invoke(null, new object[] { three, 1, false }) == 1 && (int)agree.Invoke(null, new object[] { three, 2, false }) == 2, "Scripted modes: BURST and SEMI are told apart by the count");
            Check((int)agree.Invoke(null, new object[] { three, 1, true }) == 0, "Scripted modes: a gun that is automatic is on AUTO, whatever was counted");
        }

        /// <summary>The laser's place on a panel as a screen's pixel, for scripts that read the mouse (ScriptPointer.Pixels).</summary>
        private static void ScriptPointerTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo m = mod.GetType("RavenfieldVR.Input.ScriptPointer")?.GetMethod("Pixels", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(m != null, "Script pointer: Pixels found");
            if (m == null)
            {
                return;
            }
            UnityEngine.Vector3? P(float x, float y, UnityEngine.Rect r)
            {
                object[] a = { new UnityEngine.Vector2(x, y), r, 1920f, 1080f, null };
                return (bool)m.Invoke(null, a) ? (UnityEngine.Vector3)a[4] : (UnityEngine.Vector3?)null;
            }
            var centred = new UnityEngine.Rect(-800f, -450f, 1600f, 900f);
            UnityEngine.Vector3? mid = P(0f, 0f, centred), low = P(-800f, -450f, centred), top = P(800f, 450f, centred);
            Check(mid.HasValue && Math.Abs(mid.Value.x - 960f) < 0.01f && Math.Abs(mid.Value.y - 540f) < 0.01f, "Script pointer: a panel's middle is the screen's");
            Check(low.HasValue && low.Value.magnitude < 0.01f && top.HasValue && Math.Abs(top.Value.x - 1920f) < 0.01f && Math.Abs(top.Value.y - 1080f) < 0.01f, "Script pointer: its corners are the screen's corners");
            Check(!P(0f, 0f, new UnityEngine.Rect(0f, 0f, 0f, 900f)).HasValue, "Script pointer: a panel with no width gives no place");
        }

        /// <summary>What a button is called on the game's own key prompts, from SteamVR's binding paths (ControllerGlyphs.Name).</summary>
        private static void ControllerGlyphTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo name = mod.GetType("RavenfieldVR.UI.ControllerGlyphs")?.GetMethod("Name", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(name != null, "Controller prompts: Name found");
            if (name == null)
            {
                return;
            }
            string N(string device, string input, string slot) => (string)name.Invoke(null, new object[] { device, input, slot });
            Check(N("/user/hand/right", "/input/trigger", "click") == "RIGHT TRIGGER", "Controller prompts: the right trigger");
            Check(N("/user/hand/right", "/input/a", "long") == "HOLD A" && N("/user/hand/left", "/input/y", "double") == "Y TWICE", "Controller prompts: a held and a double press");
            Check(N("/user/hand/left", "/input/a", "single") == "LEFT A" && N("/user/hand/left", "/input/x", "click") == "X", "Controller prompts: a side only where there are two of it");
            Check(N("/user/hand/right", "/input/thumbstick", "single") == "RIGHT STICK CLICK" && N("/user/hand/left", "/input/joystick", "long") == "HOLD LEFT STICK", "Controller prompts: a stick pressed in, a stick held");
            Check(N("/user/hand/left", "/input/application_menu", "click") == "LEFT MENU" && N("", "", "") == null && N(null, null, null) == null, "Controller prompts: a wand's menu button, and nothing for nothing");
        }

        /// <summary>
        /// Gun feel (Tasks 416, 2026-11-28): the recoil spring recovers quicker the better the gun is held (one hand on a long gun
        /// slowest, rested quickest), and a heavy gun's weight lags a lift more than a lowering, a sideways move as it is.
        /// </summary>
        private static void GunFeelTests(System.Reflection.Assembly mod)
        {
            Type held = mod.GetType("RavenfieldVR.Weapons.HeldWeapon");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            Type recoil = mod.GetType("RavenfieldVR.Weapons.RecoilSpring");
            System.Reflection.MethodInfo k = recoil?.GetMethod("Stiffness", flags), lift = held?.GetMethod("LiftDrive", flags);
            Check(k != null && lift != null, "Gun feel: Stiffness and LiftDrive found");
            if (k == null || lift == null)
            {
                return;
            }
            float K(bool oneLong, bool sup, bool sh, bool rest) => (float)k.Invoke(null, new object[] { oneLong, sup, sh, rest });
            float oneLong = K(true, false, false, false), oneHand = K(false, false, false, false), two = K(false, true, false, false);
            float shoulder = K(false, true, true, false), rested = K(false, true, true, true);
            Check(oneLong == 90f && oneHand == 150f, "Gun feel: one-handed recovery as before (90 long gun, 150 otherwise)");
            Check(oneLong < oneHand && oneHand < two && two < shoulder && shoulder < rested, "Gun feel: recovery quickens with each better hold");
            Check(K(false, false, true, false) < shoulder, "Gun feel: shouldered in one hand recovers slower than with both");
            var up = (UnityEngine.Vector3)lift.Invoke(null, new object[] { new UnityEngine.Vector3(1f, 2f, 3f) });
            var down = (UnityEngine.Vector3)lift.Invoke(null, new object[] { new UnityEngine.Vector3(1f, -2f, 3f) });
            Check(up.y > 2f && down.y > -2f && down.y < 0f, "Gun feel: a lift lags more, a lowering less");
            Check(up.x == 1f && up.z == 3f && down.x == 1f && down.z == 3f, "Gun feel: sideways and forward unchanged");

            // A burst's lasting climb: it adds up over quick shots toward its cap, never past it, and comes off quicker held better.
            System.Reflection.MethodInfo add = recoil.GetMethod("AddBurstClimb", flags), rec = recoil.GetMethod("BurstRecovery", flags);
            Check(add != null && rec != null, "Gun feel: AddBurstClimb and BurstRecovery found");
            if (add == null || rec == null)
            {
                return;
            }
            var b = UnityEngine.Vector2.zero;
            var after1 = (UnityEngine.Vector2)add.Invoke(null, new object[] { b, 1f, 0f });
            for (int i = 0; i < 200; i++)
            {
                b = (UnityEngine.Vector2)add.Invoke(null, new object[] { b, 1.5f, 1f });
            }
            Check(after1.x < 0f && after1.x > -1f, "Gun feel: one shot leaves a little climb (up = negative)");
            Check(b.x >= -9.0001f && b.x < -8f && Math.Abs(b.y) <= 3.6001f, "Gun feel: a long burst climbs to its cap and no further");
            Check((float)rec.Invoke(null, new object[] { 90f }) < (float)rec.Invoke(null, new object[] { 320f }), "Gun feel: the burst comes off quicker held better");

            // The recoil spring, as StepRecoil steps it: at every stiffness of the grip states, in 11 ms frames and in 50 ms hitches, a kick
            // settles (to under 2% of its peak in a second) and never grows; a stiffer hold settles sooner.
            System.Reflection.MethodInfo spring = recoil.GetMethod("Spring", flags);
            Check(spring != null, "Gun feel: Spring found");
            if (spring != null)
            {
                float Settle(float k, float frame)
                {
                    float x = 0f, v = -100f, peak = 0f; // a kick of 100 deg/s
                    for (float t = 0f; t < 1f; t += frame)
                    {
                        object[] a = { new UnityEngine.Vector3(x, 0f, 0f), new UnityEngine.Vector3(v, 0f, 0f), k, 25f, frame };
                        spring.Invoke(null, a);
                        x = ((UnityEngine.Vector3)a[0]).x;
                        v = ((UnityEngine.Vector3)a[1]).x;
                        peak = Math.Max(peak, Math.Abs(x));
                        if (float.IsNaN(x) || Math.Abs(x) > 100f)
                        {
                            return float.MaxValue;
                        }
                    }
                    return peak > 0f ? Math.Abs(x) / peak : float.MaxValue;
                }
                bool all = true;
                foreach (float stiff in new[] { 90f, 150f, 200f, 210f, 260f, 320f, 400f })
                {
                    all &= Settle(stiff, 1f / 90f) < 0.02f && Settle(stiff, 0.05f) < 0.02f;
                }
                Check(all, "Gun feel: the recoil spring settles at every grip state, in 11 ms frames and 50 ms hitches alike");
                Check(Settle(320f, 1f / 90f) < Settle(90f, 1f / 90f), "Gun feel: a stiffer hold settles sooner");

                // A burst of ten at 700 a minute: how high it stands at the end and how far the last shots still move the gun.
                void Burst(float k, float kick, float limit, out float top, out float moves)
                {
                    UnityEngine.Vector3 x = default, v = default;
                    float next = 0f, high = 0f, low = float.MaxValue;
                    top = moves = 0f;
                    int shots = 0;
                    for (float t = 0f; shots < 11; t += 1f / 90f)
                    {
                        if (t >= next)
                        {
                            if (shots >= 8)
                            {
                                moves = Math.Max(moves, high - low);
                            }
                            high = 0f;
                            low = float.MaxValue;
                            v.x -= kick;
                            shots++;
                            next += 60f / 700f;
                        }
                        object[] a = { x, v, k, limit, 1f / 90f };
                        spring.Invoke(null, a);
                        x = (UnityEngine.Vector3)a[0];
                        v = (UnityEngine.Vector3)a[1];
                        high = Math.Max(high, -x.x);
                        low = Math.Min(low, -x.x);
                        top = Math.Max(top, -x.x);
                    }
                }
                Burst(90f, 195f, 25f, out float oneHandTop, out float oneHandMoves); // an M4 in one hand
                Burst(210f, 100f, 25f, out float twoTop, out float twoMoves); // and in two
                Check(oneHandTop < 24f && oneHandMoves > 1.5f, "Gun feel: a burst in one hand never stands pinned, each shot still moves the gun (" + oneHandTop + ", " + oneHandMoves + ")");
                Check(twoTop < 8f && twoMoves > 1f && twoTop < oneHandTop * 0.6f, "Gun feel: held in two hands the burst stays low (" + twoTop + ", " + twoMoves + ")");
                Burst(112f, 1.05f, 0.06f, out float pushed, out float pushMoves);
                Check(pushed < 0.058f && pushMoves > 0.004f, "Gun feel: nor is it pinned at the furthest push (" + pushed + ", " + pushMoves + ")");
            }

            System.Reflection.MethodInfo tire = held.GetMethod("StepFatigue", flags);
            Check(tire != null, "Gun feel: StepFatigue found");
            if (tire != null)
            {
                float F(float f, bool outHeld, float seconds)
                {
                    for (int i = 0; i < (int)(seconds * 90f); i++)
                    {
                        f = (float)tire.Invoke(null, new object[] { f, outHeld, 1f / 90f });
                    }
                    return f;
                }
                Check(F(-0.2f, true, 3.9f) <= 0f && F(-0.2f, true, 6f) > 0f, "Gun feel: the arm tires only after 4 s held out");
                Check(Math.Abs(F(-0.2f, true, 60f) - 1f) < 1e-4f, "Gun feel: tired at most 1");
                Check(Math.Abs(F(1f, false, 3.1f) + 0.2f) < 1e-4f, "Gun feel: rested again in 3 s");
            }

            System.Reflection.MethodInfo spread = held.GetMethod("SpreadKick", flags);
            Check(spread != null, "Gun feel: SpreadKick found");
            if (spread != null)
            {
                float P(float m) => (float)spread.Invoke(null, new object[] { m });
                Check(P(0f) == 1f && Math.Abs(P(0.1f) - 1.1f) < 1e-4f && Math.Abs(P(0.5f) - 0.9f) < 1e-4f && P(0.2f) > P(0.3f),
                    "Gun feel: hands further apart take more of the kick (1 one-handed)");
            }

            // The mod's own shot cycle (a gun whose fire clip never takes its slide back): home at the start and the end, all the way back
            // at a third, never past its travel.
            System.Reflection.MethodInfo cycle = mod.GetType("RavenfieldVR.Weapons.ReloadInteractions")?.GetMethod("ShotCycleShare", flags);
            Check(cycle != null, "Gun feel: ShotCycleShare found");
            if (cycle != null)
            {
                float C(float u) => (float)cycle.Invoke(null, new object[] { u });
                bool inRange = true;
                for (float u = 0f; u <= 1.001f; u += 0.05f)
                {
                    inRange &= C(u) >= 0f && C(u) <= 1f;
                }
                Check(C(0f) == 0f && Math.Abs(C(0.3f) - 1f) < 1e-5f && C(1f) < 1e-5f && C(0.15f) > 0.4f && C(0.7f) < C(0.4f) && inRange,
                    "Gun feel: a shot's cycle goes back fast and home with the spring");
            }

            // Vehicle states: a tick before the last taken is older, also across the 16-bit wrap; the same tick is not.
            System.Reflection.MethodInfo older = mod.GetType("RavenfieldVR.Net.NetVehicles")?.GetMethod("TickIsOlder", flags);
            Check(older != null, "Net: TickIsOlder found");
            if (older != null)
            {
                bool O(int a, int b) => (bool)older.Invoke(null, new object[] { a, b });
                Check(O(5, 6) && !O(6, 5) && !O(7, 7) && O(65535, 2) && !O(2, 65535) && O(100, 30000) && !O(30000, 100),
                    "Net: a vehicle state told before the last one is left out, also across the wrap");
            }

            // A charging handle that stays forward on a real gun's shot (an AR's T, the F2000's) is not cycled by the mod; one carrying the bolt is.
            System.Reflection.MethodInfo stays = mod.GetType("RavenfieldVR.Weapons.ReloadInteractions")?.GetMethod("HandleStaysOnShot", flags);
            Check(stays != null, "Gun feel: HandleStaysOnShot found");
            if (stays != null)
            {
                bool S(string m) => (bool)stays.Invoke(null, new object[] { m });
                Check(S("reload motion (charging handle)") && S("reload motion (charging handle) (AR-pattern: its own handle)")
                      && S("reload motion (charging handle carrying the bolt) (AR-pattern: its own handle)"),
                    "Gun feel: an AR's or F2000's charging handle stays forward on a shot");
                Check(!S("reload motion (charging handle carrying the bolt)") && !S("fire motion") && !S("name 'Slide'") && !S(null)
                      && !S("fire motion + its T handle '416F ZG' (still in the animations)"),
                    "Gun feel: a slide, a bolt carrier or a handle carrying the bolt still cycles on a shot");
            }

            // The next shell of a reach: drawn back 1.5 cm or more, it goes in over the push back to where the last one went in.
            System.Reflection.MethodInfo nextShell = mod.GetType("RavenfieldVR.Weapons.ReloadInteractions")?.GetMethod("NextShellDepth", flags);
            Check(nextShell != null, "Shells: NextShellDepth found");
            if (nextShell != null)
            {
                float N(float along, float back) => (float)nextShell.Invoke(null, new object[] { along, 0.5f, back, 0.06f });
                Check(N(0.495f, 0.005f) == 0f, "Shells: not drawn back far enough, the next shell stays at the mouth");
                Check(N(0.47f, 0.03f) == 0f && Math.Abs(N(0.49f, 0.03f) - 0.06f) < 1e-5f && Math.Abs(N(0.5f, 0.03f) - 0.06f) < 1e-5f && Math.Abs(N(0.48f, 0.03f) - 0.03f) < 1e-5f,
                    "Shells: drawn back 3 cm, it goes in over the push back to a centimetre short of where the last went in");
            }

            // A magazine turned too far at the well's mouth catches on the lip; lined up, aside, deeper or held some other way it does not.
            System.Reflection.MethodInfo snag = mod.GetType("RavenfieldVR.Weapons.ReloadInteractions")?.GetMethod("Snags", flags);
            Check(snag != null, "Gun feel: Snags found");
            if (snag != null)
            {
                bool S(float lat, float along, float angle) => (bool)snag.Invoke(null, new object[] { lat, 0.035f, along, angle, 35f });
                Check(S(0.01f, 0.005f, 50f), "Gun feel: a magazine turned 50 deg at the mouth snags");
                Check(!S(0.01f, 0.005f, 20f) && !S(0.05f, 0.005f, 50f) && !S(0.01f, 0.03f, 50f) && !S(0.01f, 0.005f, 90f),
                    "Gun feel: no snag lined up, aside, deeper in, or held crosswise");
            }
        }

        /// <summary>A short clip named as a whole reload is bound to no one hand action (WeaponAnalyzer.WholeReloadName, 2026-11-08).</summary>
        private static void WholeReloadNameTests(System.Reflection.Assembly mod)
        {
            var rx = mod.GetType("RavenfieldVR.Weapons.WeaponAnalyzer")?.GetField("WholeReloadName",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as System.Text.RegularExpressions.Regex;
            Check(rx != null, "Whole reload names: WeaponAnalyzer.WholeReloadName found");
            if (rx == null)
            {
                return;
            }
            foreach (string n in new[] { "Garand Reload Full", "AK_ReloadEmpty", "M4_Reload_Tactical", "full_reload_02", "Tactical Reload" })
            {
                Check(rx.IsMatch(n), $"Whole reload names: '{n}' is a whole reload");
            }
            foreach (string n in new[] { "Greaser_Reload_01", "Handguns_.357_Condor_Reload_01", "P220 BOLT GO", "SA80_Reload_Mag_In_01", "reload_fuller" })
            {
                Check(!rx.IsMatch(n), $"Whole reload names: '{n}' is not");
            }
        }

        /// <summary>
        /// A rack sound's two strokes (RackSplit.Split, 2026-11-08): a clip with the pull, a quiet gap and the slide home is cut in the gap;
        /// one stroke, or one with a faint rattle after it, is not cut.
        /// </summary>
        private static void RackSplitTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo split = mod.GetType("RavenfieldVR.Weapons.RackSplit")?.GetMethod("Split",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(split != null, "Rack split: RackSplit.Split found");
            if (split == null)
            {
                return;
            }
            const int hz = 44100;
            float[] Clip(float seconds, params float[][] bursts) // each burst: from, to (s), level
            {
                var s = new float[(int)(seconds * hz) * 2];
                for (int f = 0; f < s.Length / 2; f++)
                {
                    float time = f / (float)hz, a = 0f;
                    foreach (float[] bu in bursts)
                    {
                        if (time >= bu[0] && time < bu[1])
                        {
                            a = Math.Max(a, bu[2] * (float)Math.Sin(f * 0.7));
                        }
                    }
                    s[2 * f] = s[2 * f + 1] = a;
                }
                return s;
            }
            float At(float[] s) => (float)split.Invoke(null, new object[] { s, 2, hz });
            float two = At(Clip(0.5f, new[] { 0.02f, 0.12f, 0.9f }, new[] { 0.22f, 0.3f, 0.8f }));
            Check(two > 0.12f && two < 0.22f, $"Rack split: pull, 100 ms gap, home: cut in the gap ({two:0.000} s)");
            System.Reflection.MethodInfo noGap = split.DeclaringType.GetMethod("SplitNoGap", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Check(noGap != null, "Rack split: RackSplit.SplitNoGap found");
            if (noGap != null)
            {
                float Both(float[] s) => (float)noGap.Invoke(null, new object[] { s, 2, hz });
                float touching = Both(Clip(0.68f, new[] { 0.03f, 0.3f, 0.8f }, new[] { 0.3f, 0.36f, 0.3f }, new[] { 0.36f, 0.6f, 0.9f }));
                Check(touching > 0.29f && touching < 0.37f, $"Rack split (one clip for both): pull and home with no gap, a dip between: cut in the dip ({touching:0.000} s)");
                float early = Both(Clip(0.68f, new[] { 0.03f, 0.1f, 0.7f }, new[] { 0.1f, 0.15f, 0.2f }, new[] { 0.15f, 0.24f, 0.9f }, new[] { 0.24f, 0.68f, 0.05f }));
                Check(early > 0.09f && early < 0.16f, $"Rack split (one clip for both): both strokes in its first third, a tail after: cut between them ({early:0.000} s)");
                float single = Both(Clip(0.6f, new[] { 0.02f, 0.15f, 0.9f }, new[] { 0.15f, 0.6f, 0.1f }));
                Check(single < 0f, $"Rack split (one clip for both): one stroke and its tail: not cut ({single:0.000})");
            }
            float one = At(Clip(0.4f, new[] { 0.02f, 0.15f, 0.9f }));
            Check(one < 0f, $"Rack split: one stroke: not cut ({one:0.000})");
            float rattle = At(Clip(0.4f, new[] { 0.02f, 0.12f, 0.9f }, new[] { 0.2f, 0.3f, 0.15f }));
            Check(rattle < 0f, $"Rack split: one stroke and a faint rattle: not cut ({rattle:0.000})");
            float close = At(Clip(0.4f, new[] { 0.02f, 0.1f, 0.9f }, new[] { 0.11f, 0.2f, 0.9f }));
            Check(close < 0f, $"Rack split: two strokes with no gap between: not cut ({close:0.000})");
            float quietPull = At(Clip(0.5f, new[] { 0.02f, 0.12f, 0.35f }, new[] { 0.24f, 0.32f, 1.0f }));
            Check(quietPull > 0.12f && quietPull < 0.24f, $"Rack split: a quiet pull, then a slam home three times as loud: cut in the gap ({quietPull:0.000} s)");
            float faintBefore = At(Clip(0.4f, new[] { 0.01f, 0.05f, 0.12f }, new[] { 0.15f, 0.3f, 0.9f }));
            Check(faintBefore < 0f, $"Rack split: a faint handling noise before one stroke: not cut ({faintBefore:0.000})");
            // A slice of a clip that cannot be read (a mod's compressed reload sound: the Glock 17's pull, 2026-11-10): cut by the
            // reload animation's slide-home moment when it falls inside the slice, else after 55% of a long one, else left whole.
            System.Reflection.MethodInfo guess = mod.GetType("RavenfieldVR.Weapons.RackSplit")?.GetMethod("GuessCut",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(guess != null, "Rack split: RackSplit.GuessCut found");
            if (guess != null)
            {
                float Cut(float start, float length, float source, float home, out bool byAnimation)
                {
                    object[] a = { start, length, source, home, false };
                    float r = (float)guess.Invoke(null, a);
                    byAnimation = (bool)a[4];
                    return r;
                }
                float inside = Cut(0.50f, 0.56f, 0.56f, 0.80f, out bool anim);
                Check(anim && Math.Abs(inside - 0.78f) < 0.001f, $"Rack guess: the slide goes home 0.24 s after the pull, inside the slice: cut 20 ms before it ({inside:0.000} s)");
                float after = Cut(0.50f, 0.20f, 0.56f, 1.40f, out anim);
                Check(!anim && after < 0f, $"Rack guess: the slide goes home after the slice's end, a short slice: left whole ({after:0.000})");
                float unknown = Cut(0.50f, 0.50f, 0.56f, -1f, out anim);
                Check(!anim && Math.Abs(unknown - 0.775f) < 0.001f, $"Rack guess: no slide-home moment known, a long slice: its first 55% ({unknown:0.000} s)");
                float shortOne = Cut(0.50f, 0.22f, 0.56f, -1f, out anim);
                Check(shortOne < 0f, $"Rack guess: no moment known, a short slice: left whole ({shortOne:0.000})");
                float before = Cut(0.50f, 0.50f, 0.90f, 0.40f, out anim);
                Check(!anim && before > 0.5f, $"Rack guess: the slide's home moment lies before the pull (another part of the reload): not cut by it ({before:0.000} s, the long slice's 55%)");
            }
        }

        /// <summary>
        /// A frame the compositor reused (PerfProbe.Reused, 2026-11-08): reprojection for the CPU or the GPU, motion smoothing, or presented twice;
        /// not the flag that only says asynchronous reprojection is on (every frame through Link), nor the predicted-frame count.
        /// </summary>
        private static void ReusedFrameTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo reused = mod.GetType("RavenfieldVR.Core.PerfProbe")?.GetMethod("Reused",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(reused != null, "Reused frames: PerfProbe.Reused found");
            if (reused == null)
            {
                return;
            }
            foreach (uint[] c in new[] { new uint[] { 0x04, 1, 0 }, new uint[] { 0x00, 1, 0 }, new uint[] { 0xF4, 1, 0 }, new uint[] { 0x01, 1, 1 },
                         new uint[] { 0x06, 1, 1 }, new uint[] { 0x0C, 1, 1 }, new uint[] { 0x04, 2, 1 } })
            {
                bool got = (bool)reused.Invoke(null, new object[] { c[0], c[1] });
                Check(got == (c[2] == 1), $"Reused frames: flags 0x{c[0]:X2}, {c[1]} present(s) read as {(c[2] == 1 ? "reused" : "shown fresh")}");
            }
        }

        /// <summary>
        /// A belt's rounds (BeltStrip.RoundAt, 2026-10-29): ten rounds held end in the hand, ten hanging or laid start at the box mouth
        /// (they began in the air, 22 cm off the box), and a full belt spans the strip.
        /// </summary>
        private static void BeltRoundTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo at = mod.GetType("RavenfieldVR.Weapons.BeltStrip")?.GetMethod("RoundAt",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(at != null, "Belt: RoundAt found");
            if (at == null)
            {
                return;
            }
            float T(int i, int count, bool fromMouth) => (float)at.Invoke(null, new object[] { i, count, 0.3f, fromMouth });
            Check(Math.Abs(T(0, 10, true)) < 1e-5f && Math.Abs(T(9, 10, true) - 9 * 0.0115f / 0.3f) < 1e-4f, "Belt: a short belt hanging starts at the box mouth");
            Check(Math.Abs(T(0, 10, false) - 1f) < 1e-5f && T(9, 10, false) > 0.6f, "Belt: a short belt held ends in the hand");
            Check(T(26, 27, true) > 0.99f && T(26, 27, false) < 0.01f, "Belt: a full belt spans the strip");

            // Kept out of the box (BeltStrip.KeptOut, 2026-11-03: the belt hung through its box): a round 1 cm inside the box's +x face
            // comes out 8 mm past it, turned with the box; one outside stays where it is.
            System.Reflection.MethodInfo kept = mod.GetType("RavenfieldVR.Weapons.BeltStrip")?.GetMethod("KeptOut",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Type pose = mod.GetType("RavenfieldVR.Runtime.RigidPose");
            Check(kept != null && pose != null, "Belt: KeptOut found");
            if (kept == null || pose == null)
            {
                return;
            }
            object frame = Activator.CreateInstance(pose, new UnityEngine.Vector3(1f, 2f, 3f), new UnityEngine.Quaternion(0f, 0.70710678f, 0f, 0.70710678f));
            var box = new UnityEngine.Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.1f, 0.2f, 0.4f));
            // (The box turned 90 degrees about y: its +x face looks along world -z.)
            UnityEngine.Vector3 K(UnityEngine.Vector3 p) => (UnityEngine.Vector3)kept.Invoke(null, new object[] { p, frame, box });
            UnityEngine.Vector3 inside = K(new UnityEngine.Vector3(1f, 2.05f, 3f - 0.04f)), outside = new UnityEngine.Vector3(1f, 2f, 2.9f);
            Check(Math.Abs(inside.z - (3f - 0.058f)) < 1e-4f && Math.Abs(inside.x - 1f) < 1e-4f && Math.Abs(inside.y - 2.05f) < 1e-4f,
                  $"Belt: a round inside the box comes out through its nearest face ({inside.x:0.000}, {inside.y:0.000}, {inside.z:0.000})");
            Check(K(outside) == outside, "Belt: a round outside the box stays where it is");

            // Crosses (2026-11-03): a line down through the box from above it crosses it; one beside it, or ending above it, does not.
            System.Reflection.MethodInfo crosses = mod.GetType("RavenfieldVR.Weapons.BeltStrip")?.GetMethod("Crosses",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(crosses != null, "Belt: Crosses found");
            if (crosses == null)
            {
                return;
            }
            bool X(UnityEngine.Vector3 a, UnityEngine.Vector3 b) => (bool)crosses.Invoke(null, new object[] { a, b, frame, box });
            Check(X(new UnityEngine.Vector3(1f, 2.3f, 3f), new UnityEngine.Vector3(1f, 1.7f, 3f)), "Belt: a line down through the box crosses it");
            Check(!X(new UnityEngine.Vector3(1.3f, 2.3f, 3f), new UnityEngine.Vector3(1.3f, 1.7f, 3f)) && !X(new UnityEngine.Vector3(1f, 2.4f, 3f), new UnityEngine.Vector3(1f, 2.2f, 3f)),
                  "Belt: a line beside the box, or ending above it, does not");
        }

        /// <summary>
        /// A holstered copy near the eyes (HolsterDisplay.NearEyesNext, 2026-10-30): hidden within the distance while faced, shown
        /// again only 3 cm farther or a tenth less faced, so a head held on the line does not flip it every frame.
        /// </summary>
        private static void HolsterEyeTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo next = mod.GetType("RavenfieldVR.Weapons.HolsterDisplay")?.GetMethod("NearEyesNext",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(next != null, "Holster: NearEyesNext found");
            if (next == null)
            {
                return;
            }
            bool N(bool was, float distance, float facing) => (bool)next.Invoke(null, new object[] { was, distance, 0.3f, facing });
            Check(N(false, 0.25f, 0.5f) && !N(false, 0.31f, 0.5f) && !N(false, 0.25f, 0.15f), "Holster: hidden within the distance while faced only");
            Check(N(true, 0.32f, 0.5f) && N(true, 0.25f, 0.15f), "Holster: a hidden copy stays hidden inside the band");
            Check(!N(true, 0.34f, 0.5f) && !N(true, 0.25f, 0.05f), "Holster: shown again 3 cm farther or a tenth less faced");
        }

        /// <summary>
        /// The mod's loose bodies (RestingBodies.Interpolated, 2026-10-31): drawn without interpolation only while they lie asleep and
        /// nothing holds them; awake, or kinematic in a hand, interpolated.
        /// </summary>
        private static void RestingBodyTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo smooth = mod.GetType("RavenfieldVR.Weapons.RestingBodies")?.GetMethod("Interpolated",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(smooth != null, "Resting bodies: Interpolated found");
            if (smooth == null)
            {
                return;
            }
            bool Smooth(bool kinematic, bool sleeping) => (bool)smooth.Invoke(null, new object[] { kinematic, sleeping });
            Check(!Smooth(false, true), "Resting bodies: asleep on the ground: not interpolated");
            Check(Smooth(false, false) && Smooth(true, true) && Smooth(true, false), "Resting bodies: awake, or held (kinematic): interpolated");
        }

        /// <summary>Stand-ins for a camera's scripts: an image effect (it has OnRenderImage, private as Unity's are) and a plain one.</summary>
        private sealed class FakeImageEffect
        {
            private void OnRenderImage(UnityEngine.RenderTexture source, UnityEngine.RenderTexture destination)
            {
            }
        }

        private sealed class FakePlainScript
        {
            private void Update()
            {
            }
        }

        /// <summary>
        /// Which scripts on a suppressed game camera are image effects (CameraSuppressor.ImageEffect, 2026-10-31): one with OnRenderImage,
        /// private or not, is; one without is not; the answer is the same when asked again (kept a kind).
        /// </summary>
        private static void ImageEffectTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo effect = mod.GetType("RavenfieldVR.Rig.CameraSuppressor")?.GetMethod("ImageEffect",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(effect != null, "Image effects: ImageEffect found");
            if (effect == null)
            {
                return;
            }
            bool Is(Type t) => (bool)effect.Invoke(null, new object[] { t });
            Check(Is(typeof(FakeImageEffect)) && Is(typeof(FakeImageEffect)), "Image effects: a script with OnRenderImage is one (and again from the kept answer)");
            Check(!Is(typeof(FakePlainScript)), "Image effects: a script without it is not");
        }

        /// <summary>
        /// Every preset of the mod's draws the terrain instanced (GraphicsPresets.Profile.TerrainInstanced, 2026-10-31), as the game's own
        /// top terrain quality does: a preset added or edited later keeps it unless it says otherwise.
        /// </summary>
        private static void PresetTerrainTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public
                                                       | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            Type presets = mod.GetType("RavenfieldVR.Core.GraphicsPresets");
            var profiles = presets?.GetField("Profiles", any)?.GetValue(null) as System.Collections.IDictionary;
            Check(profiles != null && profiles.Count >= 4, "Presets: the profiles read");
            if (profiles == null)
            {
                return;
            }
            foreach (System.Collections.DictionaryEntry kv in profiles)
            {
                object instanced = kv.Value.GetType().GetField("TerrainInstanced", any)?.GetValue(kv.Value);
                Check(instanced is bool b && b, $"Presets: {kv.Key} draws the terrain instanced");
            }
        }

        /// <summary>
        /// Which renderers leave their materials to instancing (InstancedObjects.Eligible, 2026-10-31): a plain prop's do; a static-batched
        /// one's, a lightmapped one's (index 0-65533) and the mod's UI and first-person layers' never.
        /// </summary>
        private static void InstancedObjectTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo eligible = mod.GetType("RavenfieldVR.Core.InstancedObjects")?.GetMethod("Eligible",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(eligible != null, "Instanced objects: Eligible found");
            if (eligible == null)
            {
                return;
            }
            bool Eligible(int layer, bool batched, int lightmap) => (bool)eligible.Invoke(null, new object[] { layer, batched, lightmap });
            Check(Eligible(0, false, -1) && Eligible(0, false, 0xFFFE), "Instanced objects: a plain prop, not lightmapped");
            Check(!Eligible(0, true, -1), "Instanced objects: never a static-batched one");
            Check(!Eligible(0, false, 0) && !Eligible(0, false, 3), "Instanced objects: never a lightmapped one");
            Check(!Eligible(5, false, -1) && !Eligible(18, false, -1), "Instanced objects: never the mod's UI or first-person layer");
        }

        /// <summary>
        /// The level's tiny distant objects (TinyObjects.NextHidden, 2026-10-31): a 1 m crate hidden past 250 m and drawn again only
        /// inside 200 m (no blinking on the line), a 10 m wall never hidden at 2 km, a crate at arm's length always drawn.
        /// </summary>
        private static void TinyObjectTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo next = mod.GetType("RavenfieldVR.Core.TinyObjects")?.GetMethod("NextHidden",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(next != null, "Tiny objects: NextHidden found");
            if (next == null)
            {
                return;
            }
            bool Next(bool hidden, float size, float distance) => (bool)next.Invoke(null, new object[] { hidden, size, distance });
            Check(!Next(false, 1f, 240f) && Next(false, 1f, 260f), "Tiny objects: a 1 m crate hidden past 250 m, not before");
            Check(Next(true, 1f, 210f) && !Next(true, 1f, 190f), "Tiny objects: drawn again only inside 200 m (hidden between 200 and 250 m stays so)");
            Check(!Next(false, 10f, 2000f), "Tiny objects: a 10 m wall is never hidden within the far clip");
            Check(!Next(false, 0.3f, 1f) && !Next(true, 0.3f, 0f), "Tiny objects: at arm's length (and at the head) always drawn");
            System.Reflection.MethodInfo angle = mod.GetType("RavenfieldVR.Core.TinyObjects")?.GetMethod("AngleFor",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(angle != null, "Tiny objects: AngleFor found");
            if (angle != null)
            {
                float At(int px, float fov) => (float)angle.Invoke(null, new object[] { px, fov });
                Check(Math.Abs(At(1357, 1.75f) - 0.00387f) < 0.0001f, $"Tiny objects: three pixels of the user's Medium eye ({At(1357, 1.75f):0.00000} rad)");
                Check(At(2600, 1.75f) < At(1357, 1.75f), "Tiny objects: a bigger eye hides smaller angles only");
                Check(At(0, 1.75f) == 0.004f && At(1357, 0f) == 0.004f, "Tiny objects: no eyes known: the default");
                Check(At(100, 3f) == 0.008f && At(100000, 1f) == 0.002f, "Tiny objects: kept between 0.002 and 0.008");
            }
        }

        /// <summary>
        /// The names that hide a part as ammunition (2026-10-30): a reload helper (WeaponAnalyzer.HelperNamedAsAmmunition: the M4A1's
        /// 'zZ008 MAG', the P220's spaced-out 'dan    xia', loose rounds; not the PKM's 'eo', an optic, a radio, a spring) and an arm
        /// mesh (NamedAsAmmunition: a magazine on the arm, but never one also named as the arm).
        /// </summary>
        private static void AmmoNameTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            Type analyzer = mod.GetType("RavenfieldVR.Weapons.WeaponAnalyzer");
            System.Reflection.MethodInfo helper = analyzer?.GetMethod("HelperNamedAsAmmunition", any);
            System.Reflection.MethodInfo arm = analyzer?.GetMethod("NamedAsAmmunition", any);
            Check(helper != null && arm != null, "Ammo names: HelperNamedAsAmmunition and NamedAsAmmunition found");
            if (helper == null || arm == null)
            {
                return;
            }
            foreach (string n in new[] { "zZ008 MAG", "QBZ95_Mag", "1911 10r mag", "dan    xia", "\u5355\u72ec\u5b50\u5f39.001", "QJB201_AmmoBox", "RFB Magazine.001", "Spare_Mag" })
            {
                Check((bool)helper.Invoke(null, new object[] { n, false }), $"Ammo names: helper '{n}' hidden while held");
            }
            foreach (string n in new[] { "eo", "spectre", "Radio call.001", "45 Spring Empty", "Scope_Mag_Cover", "Reload_Cube", "\u5f39\u5323\u91ca\u653e", "Mag Release" })
            {
                Check(!(bool)helper.Invoke(null, new object[] { n, false }), $"Ammo names: helper '{n}' stays drawn");
            }
            Check((bool)helper.Invoke(null, new object[] { "PG-7V rocket", true }), "Ammo names: a launcher's rocket helper hidden");
            foreach (string n in new[] { "Reload_Mag", "fresh magazine", "bullets" })
            {
                Check((bool)arm.Invoke(null, new object[] { n }), $"Ammo names: arm mesh '{n}' is ammunition");
            }
            foreach (string n in new[] { "Arms", "Arms_Mag", "hand_with_magazine", "Sleeve", "Gloves" })
            {
                Check(!(bool)arm.Invoke(null, new object[] { n }), $"Ammo names: arm mesh '{n}' stays an arm");
            }
        }

        /// <summary>
        /// A tube's estimated loading port (WeaponAnalyzer.EstimatedPort, 2026-10-29): 0.6 of the way from the grip to the forend
        /// and 3 cm under the bore (the R870's measured 20 cm ahead of a 33 cm forend), the forend 35 cm ahead when none is found.
        /// </summary>
        private static void ShellPortTests(System.Reflection.Assembly mod)
        {
            Type data = mod.GetType("RavenfieldVR.Weapons.WeaponRigData");
            System.Reflection.MethodInfo port = mod.GetType("RavenfieldVR.Weapons.WeaponAnalyzer")?.GetMethod("EstimatedPort",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(port != null && data != null, "Shell port: EstimatedPort found");
            if (port == null || data == null)
            {
                return;
            }
            object d = Activator.CreateInstance(data);
            data.GetField("AimAxis").SetValue(d, new UnityEngine.Vector3(0f, 0f, 1f));
            data.GetField("Up").SetValue(d, new UnityEngine.Vector3(0f, 1f, 0f));
            data.GetField("GripPoint").SetValue(d, UnityEngine.Vector3.zero);
            data.GetField("MuzzlePoint").SetValue(d, new UnityEngine.Vector3(0f, 0.05f, 0.8f));
            data.GetField("SupportPoint").SetValue(d, new UnityEngine.Vector3(0f, 0f, 0.33f));
            data.GetField("HasSupportPoint").SetValue(d, true);
            var p = (UnityEngine.Vector3)port.Invoke(null, new[] { d });
            Check(Math.Abs(p.z - 0.198f) < 1e-3f && Math.Abs(p.y - 0.02f) < 1e-3f, $"Shell port: 0.6 of the way to the forend, 3 cm under the bore ({p.z * 100f:0.0} cm ahead)");
            data.GetField("HasSupportPoint").SetValue(d, false);
            p = (UnityEngine.Vector3)port.Invoke(null, new[] { d });
            Check(Math.Abs(p.z - 0.21f) < 1e-3f, $"Shell port: no forend: taken 35 cm ahead ({p.z * 100f:0.0} cm)");
        }

        /// <summary>
        /// A gun takes its own magazine copy's box when the two clearly disagree, once (MagazineProp.AdoptCopyBounds, 2026-10-30: the
        /// magazine lined up by the copy's box, the well by the analysed one): a copy 21 cm long and 10 cm off a 13.6 cm analysed box
        /// is taken and the analysed box kept (the casings go by it); one within 2 cm and a third leaves it; a later copy is never
        /// compared (a partly drawn one shrank it).
        /// </summary>
        private static void CopyBoxTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            Type data = mod.GetType("RavenfieldVR.Weapons.WeaponRigData");
            System.Reflection.MethodInfo adopt = mod.GetType("RavenfieldVR.Weapons.MagazineProp")?.GetMethod("AdoptCopyBounds", any);
            Check(adopt != null && data != null, "Copy box: AdoptCopyBounds found");
            if (adopt == null || data == null)
            {
                return;
            }
            var analysed = new UnityEngine.Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.025f, 0.12f, 0.06f));
            object Make()
            {
                object d = Activator.CreateInstance(data);
                data.GetField("MagBounds").SetValue(d, analysed);
                return d;
            }
            UnityEngine.Bounds Box(object d) => (UnityEngine.Bounds)data.GetField("MagBounds").GetValue(d);

            object near = Make();
            adopt.Invoke(null, new object[] { near, new UnityEngine.Bounds(new UnityEngine.Vector3(0.005f, 0f, 0f), new UnityEngine.Vector3(0.026f, 0.125f, 0.062f)) });
            Check(!(bool)data.GetField("MagBoundsAdopted").GetValue(near) && Box(near).size == analysed.size,
                "Copy box: a copy within 2 cm and a third leaves the analysed box");

            object far = Make();
            var copy = new UnityEngine.Bounds(new UnityEngine.Vector3(-0.096f, 0f, -0.018f), new UnityEngine.Vector3(0.03f, 0.21f, 0.09f));
            adopt.Invoke(null, new object[] { far, copy });
            var kept = (UnityEngine.Bounds)data.GetProperty("AnalysedMagBounds").GetValue(far);
            Check(Box(far).center == copy.center && Box(far).size == copy.size && kept.size == analysed.size,
                "Copy box: a 21 cm copy 10 cm off is taken, the analysed box kept");
            adopt.Invoke(null, new object[] { far, new UnityEngine.Bounds(UnityEngine.Vector3.zero, UnityEngine.Vector3.one * 0.05f) });
            Check(Box(far).size == copy.size, "Copy box: a later copy is not compared again");
        }

        /// <summary>
        /// Magazines loaded by hand (HandLoading, the user's second version of 2026-11-03): a magazine from the pouch holds what the
        /// reserve gives a fresh one, and none (an empty one) once it gives none.
        /// </summary>
        private static void HandLoadingBagTests(System.Reflection.Assembly mod)
        {
            Type t = mod.GetType("RavenfieldVR.Weapons.HandLoading");
            System.Reflection.MethodInfo rounds = t?.GetMethod("PouchMagazineRounds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(rounds != null, "Hand loading: PouchMagazineRounds found");
            if (rounds == null)
            {
                return;
            }
            int Of(int fresh) => (int)rounds.Invoke(null, new object[] { fresh });
            Check(Of(30) == 30 && Of(12) == 12, "Hand loading: a magazine from the pouch holds what the reserve gives (30, 12)");
            Check(Of(0) == 0 && Of(-1) == 0, "Hand loading: with the reserve out the pouch gives an empty magazine (0, not a refusal)");
        }

        /// <summary>
        /// The weapon's arms' hand poses from the gun's animation, steadied (ArmIK.SteadyGrip, user 2026-11-03: the left arm away for a
        /// moment after shooting): a jump for one frame is held off and the old pose kept, a move that lasts is taken on its fifth frame, and
        /// a pose off the gun altogether is held off for as long as it lasts, once one on the gun has been seen.
        /// </summary>
        /// <summary>
        /// A magazine kept out of the gun catches up with its hand at a pace (MagazineProp.PaceBudget, 2026-11-11: it came back in one
        /// frame, 90 mm measured in the game). Played through frame by frame as the sweep uses it: 10 cm behind a still hand it arrives
        /// with no frame's step more than 9 mm over the one before; beside a hand going 2 cm a frame it stays with it; and while the
        /// player runs 3 cm a frame the run is not held back.
        /// </summary>
        /// <summary>
        /// A mounted gun taken by its handles turns with them as a rigid body round its pivot (Rig.TurretGrip.Swing, 2026-11-15): handles
        /// behind the pivot moved right turn it left, in front right; raised behind, the muzzle dips; handles under the pivot turn it by
        /// the hand's own turn; Rotate keeps Unity's sense (up by 90 takes forward to right).
        /// </summary>
        private static void TurretSwingTests(System.Reflection.Assembly mod)
        {
            Type grip = mod.GetType("RavenfieldVR.Rig.TurretGrip");
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            System.Reflection.MethodInfo swing = grip?.GetMethod("Swing", any), rotate = grip?.GetMethod("Rotate", any);
            Check(swing != null && rotate != null, "Gun grip: TurretGrip.Swing and Rotate found");
            if (swing == null || rotate == null)
            {
                return;
            }
            UnityEngine.Vector3 V(float x, float y, float z) => new UnityEngine.Vector3(x, y, z);
            UnityEngine.Vector3 R(UnityEngine.Vector3 v, UnityEngine.Vector3 axis, float deg) => (UnityEngine.Vector3)rotate.Invoke(null, new object[] { v, axis, deg });
            UnityEngine.Vector3 up = V(0f, 1f, 0f), fwd = V(0f, 0f, 1f);
            UnityEngine.Vector3 r90 = R(fwd, up, 90f);
            Check(Math.Abs(r90.x - 1f) < 1e-4 && Math.Abs(r90.z) < 1e-4, $"Gun grip: Rotate(forward, up, 90) is right ({r90.x:0.000}, {r90.z:0.000})");
            UnityEngine.Vector3 p90 = R(fwd, V(1f, 0f, 0f), 90f);
            Check(Math.Abs(p90.y + 1f) < 1e-4, $"Gun grip: Rotate(forward, right, 90) is down ({p90.y:0.000})");
            UnityEngine.Quaternion still = new UnityEngine.Quaternion(0f, 0f, 0f, 1f);
            UnityEngine.Vector3 S(UnityEngine.Vector3 g0, UnityEngine.Vector3 g1, UnityEngine.Vector3 u) => (UnityEngine.Vector3)swing.Invoke(null, new object[] { fwd, g0, g1, still, u });
            float Yaw(UnityEngine.Vector3 d) => (float)(Math.Atan2(d.x, d.z) * 180.0 / Math.PI);
            float Pitch(UnityEngine.Vector3 d) => (float)(Math.Asin(Math.Max(-1f, Math.Min(1f, d.y))) * 180.0 / Math.PI);
            // Behind the pivot, 50 cm back, moved 20 cm right: left by atan(0.2/0.5) = 21.8 degrees.
            float behind = Yaw(S(V(0f, 0f, -0.5f), V(0.2f, 0f, -0.5f), up));
            Check(behind < -20f && behind > -24f, $"Gun grip: handles behind the pivot moved right turn it left ({behind:0.0})");
            float infront = Yaw(S(V(0f, 0f, 0.5f), V(0.2f, 0f, 0.5f), up));
            Check(infront > 20f && infront < 24f, $"Gun grip: handles in front moved right turn it right ({infront:0.0})");
            float dip = Pitch(S(V(0f, 0f, -0.5f), V(0f, 0.15f, -0.5f), up));
            Check(dip < -12f && dip > -19f, $"Gun grip: handles behind raised dip the muzzle ({dip:0.0})");
            // Under the pivot, the hand not turned: no sideways turn from moving it right (its own turn would do that).
            float under = Yaw(S(V(0f, -0.1f, 0f), V(0.05f, -0.1f, 0f), up));
            Check(Math.Abs(under) < 1f, $"Gun grip: handles under the pivot do not swing it sideways by the move ({under:0.0})");
            // Across the short-arm line (19.9 vs 20.1 cm behind): no jump from the hand's own turn to the arm's swing.
            float near = Yaw(S(V(0f, 0f, -0.199f), V(0.05f, 0f, -0.199f), up)), out1 = Yaw(S(V(0f, 0f, -0.201f), V(0.05f, 0f, -0.201f), up));
            Check(Math.Abs(near - out1) < 1f, $"Gun grip: no jump crossing the short-arm line ({near:0.0} vs {out1:0.0})");
            // A tipped frame (its up is the frame's z): still turned round the real up passed in, no wrong-way swing.
            UnityEngine.Vector3 tippedUp = V(0f, 0f, 1f);
            UnityEngine.Vector3 aim = V(0f, -1f, 0f);
            UnityEngine.Vector3 t = (UnityEngine.Vector3)swing.Invoke(null, new object[] { aim, V(0f, 0.5f, 0f), V(0.2f, 0.5f, 0f), still, tippedUp });
            Check(t.x < -0.3f, $"Gun grip: in a tipped frame the swing goes round the vehicle's up (x {t.x:0.00})");
        }

        /// <summary>A closed vehicle's handwheels (Rig.VehicleInterior.Cranked): a turn is 90 degrees sideways or 30 up and down, never past 60.</summary>
        private static void CrankTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo cranked = mod.GetType("RavenfieldVR.Rig.VehicleInterior")?.GetMethod("Cranked",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Check(cranked != null, "Handwheels: VehicleInterior.Cranked found");
            if (cranked == null)
            {
                return;
            }
            UnityEngine.Vector3 C(UnityEngine.Vector3 a, int w, float d) => (UnityEngine.Vector3)cranked.Invoke(null, new object[] { a, w, d });
            UnityEngine.Vector3 fwd = new UnityEngine.Vector3(0f, 0f, 1f);
            UnityEngine.Vector3 half = C(fwd, 0, 180f);
            float yaw = (float)(Math.Atan2(half.x, half.z) * 180.0 / Math.PI);
            Check(Math.Abs(yaw - 45f) < 0.5f, $"Handwheels: half a turn of the traverse wheel is 45 degrees ({yaw:0.0})");
            UnityEngine.Vector3 up = C(fwd, 1, 180f);
            float pitch = (float)(Math.Asin(up.y) * 180.0 / Math.PI);
            Check(Math.Abs(Math.Abs(pitch) - 15f) < 0.5f, $"Handwheels: half a turn of the elevation wheel is 15 degrees ({pitch:0.0})");
            UnityEngine.Vector3 a = fwd;
            for (int i = 0; i < 20; i++)
            {
                a = C(a, 1, 360f);
            }
            float far = (float)(Math.Asin(Math.Abs(a.y)) * 180.0 / Math.PI);
            Check(far < 60.5f, $"Handwheels: cranked on and on, the gun stops short of 60 degrees ({far:0.0})");
            // A gun already over 60 (the game raised it): cranked down it comes down, cranked up it stays.
            UnityEngine.Vector3 steep = new UnityEngine.Vector3(0f, (float)Math.Sin(65.0 * Math.PI / 180.0), (float)Math.Cos(65.0 * Math.PI / 180.0));
            float s1 = (float)(Math.Asin(C(steep, 1, 60f).y) * 180.0 / Math.PI), s2 = (float)(Math.Asin(C(steep, 1, -60f).y) * 180.0 / Math.PI);
            Check(Math.Min(s1, s2) < 64f && Math.Max(s1, s2) < 65.1f, $"Handwheels: a gun over 60 degrees can be cranked down, not up ({s1:0.0}, {s2:0.0})");
        }

        /// <summary>
        /// A tank cockpit's pure parts (Rig.VehicleInterior): the two steering levers into the drive input, the turret dial's way round
        /// and the elevation dial's angle.
        /// </summary>
        private static void CockpitTests(System.Reflection.Assembly mod)
        {
            System.Type vi = mod.GetType("RavenfieldVR.Rig.VehicleInterior");
            System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            System.Reflection.MethodInfo tiller = vi?.GetMethod("TillerDrive", any);
            System.Reflection.MethodInfo azimuth = vi?.GetMethod("Azimuth", any);
            System.Reflection.MethodInfo elevation = vi?.GetMethod("Elevation", any);
            Check(tiller != null && azimuth != null && elevation != null, "Tank cockpit: TillerDrive, Azimuth and Elevation found");
            if (tiller == null || azimuth == null || elevation == null)
            {
                return;
            }
            UnityEngine.Vector2 T(float l, float r) => (UnityEngine.Vector2)tiller.Invoke(null, new object[] { l, r });
            UnityEngine.Vector2 both = T(1f, 1f);
            Check(Math.Abs(both.x) < 1e-5 && Math.Abs(both.y - 1f) < 1e-5, $"Tank levers: both pushed drive straight ahead ({both.x:0.00}, {both.y:0.00})");
            UnityEngine.Vector2 back = T(-1f, -1f);
            Check(Math.Abs(back.x) < 1e-5 && Math.Abs(back.y + 1f) < 1e-5, "Tank levers: both pulled back reverse straight");
            UnityEngine.Vector2 leftOnly = T(1f, 0f);
            Check(leftOnly.x > 0.4f && leftOnly.y > 0.4f, $"Tank levers: the left track alone turns right going forward ({leftOnly.x:0.00}, {leftOnly.y:0.00})");
            UnityEngine.Vector2 spin = T(-1f, 1f);
            Check(spin.x < -0.9f && Math.Abs(spin.y) < 1e-5, $"Tank levers: opposite ways turn on the spot, left ({spin.x:0.00})");
            UnityEngine.Vector2 over = T(5f, 5f);
            Check(Math.Abs(over.y - 1f) < 1e-5, "Tank levers: a value past the end counts as the end");
            UnityEngine.Vector2 rest = T(0f, 0f);
            Check(rest.sqrMagnitude < 1e-10, "Tank levers: both in the middle, no drive");
            float Az(float x, float y, float z) => (float)azimuth.Invoke(null, new object[] { new UnityEngine.Vector3(x, y, z) });
            float El(float x, float y, float z) => (float)elevation.Invoke(null, new object[] { new UnityEngine.Vector3(x, y, z) });
            Check(Math.Abs(Az(0f, 0f, 1f)) < 1e-4, "Turret dial: straight ahead reads 0");
            Check(Math.Abs(Az(1f, 0f, 0f) - 90f) < 1e-3, $"Turret dial: turned right reads +90 ({Az(1f, 0f, 0f):0.0})");
            Check(Math.Abs(Az(-1f, 0f, 0f) + 90f) < 1e-3, "Turret dial: turned left reads -90");
            Check(Math.Abs(Math.Abs(Az(0f, 0f, -1f)) - 180f) < 1e-3, "Turret dial: turned back reads 180");
            Check(Math.Abs(Az(1f, 0.5f, 1f) - 45f) < 1e-3, "Turret dial: the gun raised does not change its way round");
            Check(Math.Abs(El(0f, 1f, 1f) - 45f) < 1e-3, $"Elevation dial: raised 45 reads 45 ({El(0f, 1f, 1f):0.0})");
            Check(Math.Abs(El(0f, -2f, 2f) + 45f) < 1e-3, "Elevation dial: lowered reads negative, whatever the length");
            Check(Math.Abs(El(0f, 0f, 0f)) < 1e-6, "Elevation dial: no direction reads level");
            System.Reflection.MethodInfo lever = vi.GetMethod("LeverValue", any);
            Check(lever != null, "Tank levers: LeverValue found");
            if (lever == null)
            {
                return;
            }
            float L(float y, float z) => (float)lever.Invoke(null, new object[] { new UnityEngine.Vector3(0f, y, z) });
            Check(Math.Abs(L(0.3f, 0f)) < 1e-5, "Tank levers: the palm straight over the pivot reads the middle");
            float fifteen = L(0.3f * (float)Math.Cos(15 * Math.PI / 180), 0.3f * (float)Math.Sin(15 * Math.PI / 180));
            Check(Math.Abs(fifteen - 0.5f) < 1e-3, $"Tank levers: 15 degrees forward is half ({fifteen:0.000})");
            Check(L(0.3f, -0.5f) < -0.99f, "Tank levers: far back is full back");
            Check(L(-0.2f, 0.1f) > 0.99f, "Tank levers: a palm under the pivot's height in front reads full forward, not back");
            Check(L(-0.2f, -0.1f) < -0.99f, "Tank levers: a palm under the pivot's height behind reads full back");
            System.Reflection.MethodInfo drop = vi.GetMethod("AimDrop", any), screen = vi.GetMethod("ScreenDrop", any);
            Check(drop != null && screen != null, "Fire control: AimDrop and ScreenDrop found");
            if (drop == null || screen == null)
            {
                return;
            }
            float D(float r, float v, float g) => (float)drop.Invoke(null, new object[] { r, v, g });
            float S(float a, float f, float h) => (float)screen.Invoke(null, new object[] { a, f, h });
            // A round at 300 m/s under 9.81: at 450 m, half asin(9.81 * 450 / 90000) = 1.405 degrees.
            float d450 = D(450f, 300f, 9.81f);
            Check(Math.Abs(d450 - 1.405f) < 0.01f, $"Fire control: 450 m at 300 m/s needs 1.405 deg ({d450:0.000})");
            // Fired so, it comes down at the range: R = v^2 sin(2 theta) / g.
            double landed = 300.0 * 300.0 * Math.Sin(2.0 * d450 * Math.PI / 180.0) / 9.81;
            Check(Math.Abs(landed - 450.0) < 0.5, $"Fire control: the angle brings the round down at 450 m ({landed:0.0})");
            Check(D(900f, 300f, 9.81f) > d450 * 1.9f, "Fire control: twice the range, about twice the angle (flat fire)");
            Check(float.IsNaN(D(20000f, 300f, 9.81f)), "Fire control: past the round's reach, no angle (NaN)");
            Check(Math.Abs(D(450f, 300f, 0f)) < 1e-6f, "Fire control: a round that does not fall needs no lift");
            Check(float.IsNaN(D(450f, 0f, 9.81f)), "Fire control: no speed, no angle");
            float s20 = S(20f, 40f, 0.2f);
            Check(Math.Abs(s20 - 0.1f) < 1e-4f, $"Fire control: half the view's height down is at the screen's edge ({s20:0.0000})");
            Check(S(2f, 13f, 0.2f) > S(2f, 40f, 0.2f) * 3f, "Fire control: zoomed in, the mark sits further down the screen");
            System.Reflection.MethodInfo onRim = mod.GetType("RavenfieldVR.Rig.CockpitPin")?.GetMethod("OnRim", any);
            Check(onRim != null, "Hand on a rim: CockpitPin.OnRim found");
            if (onRim == null)
            {
                return;
            }
            UnityEngine.Vector3 R(UnityEngine.Vector3 c, UnityEngine.Vector3 ax, float r, UnityEngine.Vector3 p) => (UnityEngine.Vector3)onRim.Invoke(null, new object[] { c, ax, r, p });
            UnityEngine.Vector3 o = UnityEngine.Vector3.zero, fwd = new UnityEngine.Vector3(0f, 0f, 1f);
            UnityEngine.Vector3 top = R(o, fwd, 0.2f, new UnityEngine.Vector3(0f, 0.5f, 0.3f));
            Check(Math.Abs(top.y - 0.2f) < 1e-5f && Math.Abs(top.x) < 1e-5f && Math.Abs(top.z) < 1e-5f, $"Hand on a rim: a palm over and in front of the wheel closes on its top ({top.x:0.00}, {top.y:0.00}, {top.z:0.00})");
            UnityEngine.Vector3 side = R(o, fwd, 0.2f, new UnityEngine.Vector3(0.05f, 0f, 0f));
            Check(Math.Abs(side.x - 0.2f) < 1e-5f, "Hand on a rim: a palm inside the rim closes on the rim, not in the middle");
            UnityEngine.Vector3 mid = R(o, fwd, 0.2f, o);
            Check(Math.Abs(mid.magnitude - 0.2f) < 1e-4f, "Hand on a rim: a palm at the very middle still goes onto the rim");
            System.Type pin = mod.GetType("RavenfieldVR.Rig.CockpitPin");
            System.Reflection.MethodInfo along = pin?.GetMethod("AlongBar", any), tangent = pin?.GetMethod("RimTangent", any);
            Check(along != null && tangent != null, "Fist on a bar: AlongBar and RimTangent found");
            if (along == null || tangent == null)
            {
                return;
            }
            UnityEngine.Quaternion A(UnityEngine.Vector3 u, UnityEngine.Vector3 b) => (UnityEngine.Quaternion)along.Invoke(null, new object[] { u, b });
            UnityEngine.Vector3 upNow = new UnityEngine.Vector3(0.3f, 1f, 0.2f).normalized, barX = new UnityEngine.Vector3(1f, 0f, 0f);
            UnityEngine.Vector3 laid = A(upNow, barX) * upNow;
            Check(Math.Abs(laid.x - 1f) < 1e-4f, $"Fist on a bar: the fist's line laid along the bar ({laid.x:0.000}, {laid.y:0.000}, {laid.z:0.000})");
            UnityEngine.Vector3 laidBack = A(new UnityEngine.Vector3(-0.9f, 0.1f, 0f), barX) * new UnityEngine.Vector3(-0.9f, 0.1f, 0f).normalized;
            Check(laidBack.x < -0.999f, "Fist on a bar: pointing the other way along it, it stays that way (no flip)");
            UnityEngine.Vector3 tan = (UnityEngine.Vector3)tangent.Invoke(null, new object[] { o, fwd, new UnityEngine.Vector3(0f, 0.2f, 0f) });
            Check(Math.Abs(Math.Abs(tan.x) - 1f) < 1e-4f && Math.Abs(tan.y) < 1e-4f, "Fist on a bar: at the rim's top its line runs across");
            System.Reflection.MethodInfo onto = pin.GetMethod("Onto", any);
            Check(onto != null, "Fist on a bar: Onto found");
            if (onto != null)
            {
                UnityEngine.Vector3 u0 = new UnityEngine.Vector3(0.2f, 0.9f, 0.1f).normalized;
                UnityEngine.Vector3 flipped = (UnityEngine.Quaternion)onto.Invoke(null, new object[] { u0, -u0 }) * u0;
                Check((flipped + u0).magnitude < 1e-3f, $"Fist on a bar: exactly the other way, a half turn ({flipped.x:0.00}, {flipped.y:0.00}, {flipped.z:0.00})");
                UnityEngine.Vector3 same = (UnityEngine.Quaternion)onto.Invoke(null, new object[] { u0, u0 * 2f }) * u0;
                Check((same - u0).magnitude < 1e-4f, "Fist on a bar: already along it, no turn");
            }
        }

        private static void ExpoTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo expo = mod.GetType("RavenfieldVR.Input.VehicleInput")?.GetMethod("Expo",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Check(expo != null, "Plane stick: VehicleInput.Expo found");
            if (expo == null)
            {
                return;
            }
            float E(float v) => (float)expo.Invoke(null, new object[] { v });
            Check(Math.Abs(E(1f) - 1f) < 1e-5 && Math.Abs(E(-1f) + 1f) < 1e-5 && Math.Abs(E(0f)) < 1e-6, "Plane stick: the ends and the middle are kept");
            Check(E(0.3f) < 0.15f && E(0.3f) > 0.1f, $"Plane stick: a small push gives less ({E(0.3f):0.000} for 0.3)");
            bool rising = true;
            for (float v = -1f; v < 1f; v += 0.05f)
            {
                rising &= E(v + 0.05f) > E(v);
            }
            Check(rising, "Plane stick: always rising (no dead spot, no reversal)");
        }

        private static void HeadLookTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo look = mod.GetType("RavenfieldVR.Net.NetAvatar")?.GetMethod("HeadLook",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Check(look != null, "Heads: NetAvatar.HeadLook found");
            if (look == null)
            {
                return;
            }
            UnityEngine.Vector3 Look(UnityEngine.Vector3 body, UnityEngine.Vector3 want) => (UnityEngine.Vector3)look.Invoke(null, new object[] { body, want.normalized });
            double Deg(UnityEngine.Vector3 a, UnityEngine.Vector3 b) => Math.Acos(Math.Max(-1.0, Math.Min(1.0, a.x * b.x + a.y * b.y + a.z * b.z))) * 180.0 / Math.PI;
            var fwd = new UnityEngine.Vector3(0f, 0f, 1f);
            var right = new UnityEngine.Vector3(1f, 0f, 0f);
            var up = new UnityEngine.Vector3(0f, 1f, 0f);
            UnityEngine.Vector3 ahead = Look(fwd, fwd);
            Check(Deg(ahead, fwd) < 0.5, $"Heads: looking ahead stays ahead ({Deg(ahead, fwd):0.0} deg off)");
            UnityEngine.Vector3 side = Look(fwd, new UnityEngine.Vector3(1f, 0f, 0.6f));
            Check(Deg(side, new UnityEngine.Vector3(1f, 0f, 0.6f).normalized) < 0.5 && side.x > 0f, $"Heads: 59 degrees to the right is turned there ({side.x:0.00}, {side.z:0.00})");
            UnityEngine.Vector3 behind = Look(fwd, new UnityEngine.Vector3(1f, 0f, -1f));
            Check(Math.Abs(Deg(behind, fwd) - 80.0) < 0.5 && behind.x > 0f, $"Heads: 135 degrees to the right is held at 80 ({Deg(behind, fwd):0.0} deg, on the right side)");
            UnityEngine.Vector3 left = Look(fwd, new UnityEngine.Vector3(-1f, 0f, 0f));
            Check(Math.Abs(Deg(left, fwd) - 80.0) < 0.5 && left.x < 0f, $"Heads: 90 degrees to the left is held at 80 on the left ({left.x:0.00})");
            UnityEngine.Vector3 sky = Look(fwd, new UnityEngine.Vector3(0f, 1f, 0.1f));
            Check(Math.Abs(Deg(sky, up) - 30.0) < 0.5, $"Heads: straight up is held at 60 up ({90.0 - Deg(sky, up):0.0} deg)");
            UnityEngine.Vector3 down = Look(right, new UnityEngine.Vector3(1f, -0.5f, 0f));
            Check(down.y < -0.4f && down.x > 0.85f && Math.Abs(down.z) < 1e-3f, $"Heads: a little down on a body facing right ({down.x:0.00}, {down.y:0.00}, {down.z:0.00})");
            double length = Math.Sqrt(behind.x * behind.x + behind.y * behind.y + behind.z * behind.z);
            Check(Math.Abs(length - 1.0) < 1e-4, $"Heads: the look is a unit direction ({length:0.0000})");
        }

        private static void PaceBudgetTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo budget = mod.GetType("RavenfieldVR.Weapons.MagazineProp")?.GetMethod("PaceBudget",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Check(budget != null, "Magazine pace: MagazineProp.PaceBudget found");
            if (budget == null)
            {
                return;
            }
            float Budget(float last, float behind, float hand, float rig) => (float)budget.Invoke(null, new object[] { last, behind, hand, rig });
            // Still hand, 10 cm behind.
            float gap = 0.1f, travel = 0f, lastStep = 0f, worstChange = 0f;
            int frames = 0;
            while (gap > 1e-5f && frames < 200)
            {
                float step = Math.Min(gap, Budget(travel, gap, 0f, 0f));
                worstChange = Math.Max(worstChange, Math.Abs(step - lastStep));
                lastStep = step;
                travel = step;
                gap -= step;
                frames++;
            }
            Check(frames <= 30 && worstChange <= 0.0091f, $"Magazine pace: 10 cm behind a still hand closes in {frames} frames, a step changing by {worstChange * 1000f:0.0} mm at most");
            // Beside a hand going 2 cm a frame, starting 5 cm behind it: after the first frames it does not fall further behind.
            gap = 0.05f;
            travel = 0f;
            float worstGap = 0f;
            for (int i = 0; i < 60; i++)
            {
                gap += 0.02f;
                float step = Math.Min(gap, Budget(travel, gap, 0.02f, 0f));
                travel = step;
                gap -= step;
                if (i >= 10)
                {
                    worstGap = Math.Max(worstGap, gap);
                }
            }
            Check(worstGap < 0.03f, $"Magazine pace: beside a hand going 2 cm a frame it stays within {worstGap * 1000f:0} mm of it");
            // The player running 3 cm a frame, the hand still against him: the run itself is never held back.
            float held = 0f;
            for (int i = 0; i < 30; i++)
            {
                held = Math.Max(held, 0.03f + 0.02f - Math.Min(0.05f, Budget(0f, 0.05f, 0f, 0.03f)));
            }
            Check(held <= 0.016f + 1e-5f, $"Magazine pace: the player's own way is on top of the pace ({held * 1000f:0} mm of a 20 mm gap left after a frame at 3 cm a frame)");
        }

        /// <summary>
        /// An offset setting as it is typed (VRConfig.TryParseVector, 2026-11-11): with dots and commas as the mod writes it, and with a
        /// decimal comma as a German keyboard has it; never a number that is none.
        /// </summary>
        private static void VectorSettingTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo parse = mod.GetType("RavenfieldVR.Core.VRConfig")?.GetMethod("TryParseVector");
            Check(parse != null, "Vector setting: VRConfig.TryParseVector found");
            if (parse == null)
            {
                return;
            }
            string Read(string text)
            {
                object[] a = { text, null };
                bool ok = (bool)parse.Invoke(null, a);
                var v = (UnityEngine.Vector3)a[1];
                return ok ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###}", v.x, v.y, v.z) : "no";
            }
            var cases = new[]
            {
                ("0.5, 0, -0.25", "0.5 0 -0.25"), ("0.5 0 -0.25", "0.5 0 -0.25"), ("1;2;3", "1 2 3"), ("1,2,3", "1 2 3"),
                ("0,5; 0; -0,25", "0.5 0 -0.25"), ("0,5 0 -0,25", "0.5 0 -0.25"), ("0,5, 0, -0,25", "0.5 0 -0.25"), ("0,5, 0, 0", "0.5 0 0"),
                ("1, 2", "no"), ("1,2,3,4", "no"), ("NaN, 0, 0", "no"), ("0,5,5; 0; 0", "no"), ("", "no"), ("a, b, c", "no"),
            };
            var wrong = new List<string>();
            foreach ((string text, string want) in cases)
            {
                string got = Read(text);
                if (got != want)
                {
                    wrong.Add($"'{text}' read as {got}, not {want}");
                }
            }
            Check(wrong.Count == 0, $"Vector setting: {cases.Length} ways of writing three numbers, the decimal comma too" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""));
        }

        private static void SteadyGripTests(System.Reflection.Assembly mod)
        {
            Type steady = mod.GetType("RavenfieldVR.Weapons.ArmIK+SteadyGrip");
            Type pose = mod.GetType("RavenfieldVR.Runtime.RigidPose");
            System.Reflection.MethodInfo m = steady?.GetMethod("Steady");
            Check(steady != null && pose != null && m != null, "Steady grip: ArmIK.SteadyGrip found");
            if (steady == null || pose == null || m == null)
            {
                return;
            }
            object s = Activator.CreateInstance(steady, true);
            object gun = Activator.CreateInstance(pose, new UnityEngine.Vector3(1f, 2f, 3f), new UnityEngine.Quaternion(0f, 0f, 0f, 1f));
            object At(float x) => Activator.CreateInstance(pose, new UnityEngine.Vector3(1f + x, 2f, 3f), new UnityEngine.Quaternion(0f, 0f, 0f, 1f));
            float Step(float x, bool onGun = true) => ((UnityEngine.Vector3)pose.GetField("position").GetValue(m.Invoke(s, new[] { At(x), gun, onGun, false }))).x - 1f;
            Step(0.1f);
            float blink = Step(0.5f), back = Step(0.1f);
            Check(Math.Abs(blink - 0.1f) < 1e-4 && Math.Abs(back - 0.1f) < 1e-4, $"Steady grip: a jump for one frame is held off ({blink:0.000}, then {back:0.000})");
            var lasting = new float[5];
            for (int i = 0; i < lasting.Length; i++)
            {
                lasting[i] = Step(0.4f);
            }
            Check(Math.Abs(lasting[3] - 0.1f) < 1e-4 && Math.Abs(lasting[4] - 0.4f) < 1e-4,
                  $"Steady grip: a move that lasts is taken on its fifth frame ({string.Join(", ", Array.ConvertAll(lasting, v => v.ToString("0.000")))})");
            float far = 0f;
            for (int i = 0; i < 20; i++)
            {
                far = Step(0.7f, false);
            }
            Check(Math.Abs(far - 0.4f) < 1e-4, $"Steady grip: a pose off the gun is held off however long it lasts ({far:0.000} after 20 frames)");
            var passed = (UnityEngine.Vector3)pose.GetField("position").GetValue(m.Invoke(s, new[] { At(0.9f), gun, false, true }));
            Check(Math.Abs(passed.x - 1.9f) < 1e-4, $"Steady grip: during the game's own reload a pose off the gun is taken as it comes ({passed.x - 1f:0.000})");
            object never = Activator.CreateInstance(steady, true);
            s = never;
            Step(0.1f, false);
            float kept = 0f;
            for (int i = 0; i < 6; i++)
            {
                kept = Step(0.5f, false);
            }
            Check(Math.Abs(kept - 0.5f) < 1e-4, $"Steady grip: a gun never seen on its points keeps its bones as they are ({kept:0.000})");
            // What it gives out is eased (SteadyEased, 2026-11-11): a pose taken over after its four frames is gone through over a
            // tenth of a second, no frame's step more than a third of the way, and it ends on the pose itself.
            System.Reflection.MethodInfo eased = steady.GetMethod("SteadyEased");
            Check(eased != null, "Steady grip: ArmIK.SteadyGrip.SteadyEased found");
            if (eased != null)
            {
                object e = Activator.CreateInstance(steady, true);
                int frame = 100;
                float time = 5f;
                float Out(float x)
                {
                    frame++;
                    time += 1f / 90f;
                    return ((UnityEngine.Vector3)pose.GetField("position").GetValue(eased.Invoke(e, new[] { At(x), gun, true, false, (object)frame, (object)time }))).x - 1f;
                }
                Out(0.1f);
                float last = 0.1f, worst = 0f, end = 0f;
                for (int i = 0; i < 20; i++)
                {
                    end = Out(0.4f);
                    worst = Math.Max(worst, Math.Abs(end - last));
                    last = end;
                }
                Check(worst < 0.1f && Math.Abs(end - 0.4f) < 1e-4, $"Steady grip: a pose taken over is gone through, not jumped (largest step {worst:0.000} of 0.300, ends at {end:0.000})");
            }
        }

        /// <summary>
        /// The way round the box under random boxes, gun turns and belt ends (a fixed seed; user, 2026-11-04: "the magbelt still gltiches through
        /// the mag but only if the mg is turned a little"): the belt's start just off a face, its end anywhere outside, the frame turned any
        /// way. No point of the way is inside the box, and it starts and ends where it was asked to.
        /// </summary>
        private static void BeltFuzzTests(System.Reflection.Assembly mod)
        {
            Type strip = mod.GetType("RavenfieldVR.Weapons.BeltStrip");
            Type pose = mod.GetType("RavenfieldVR.Runtime.RigidPose");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo round = strip?.GetMethod("PathRound", flags), kept = strip?.GetMethod("KeptOut", flags);
            Check(round != null && kept != null && pose != null, "Belt fuzz: PathRound found");
            if (round == null || kept == null || pose == null)
            {
                return;
            }
            System.Reflection.MethodInfo toWorld = pose.GetMethod("TransformPoint"), toLocal = pose.GetMethod("InverseTransformPoint");
            var random = new Random(1911);
            float R(double lo, double hi) => (float)(lo + random.NextDouble() * (hi - lo));
            const int Cases = 4000;
            int inside = 0, straight = 0, offEnds = 0;
            string first = null;
            for (int c = 0; c < Cases; c++)
            {
                // Any turn: a random unit quaternion, a little off level as often as far off it.
                double spread = c % 2 == 0 ? 0.25 : 1.0;
                var q = new UnityEngine.Vector4(R(-spread, spread), R(-spread, spread), R(-spread, spread), 1f).normalized;
                var at = new UnityEngine.Vector3(R(-50, 50), R(0, 80), R(-50, 50));
                object frame = Activator.CreateInstance(pose, at, new UnityEngine.Quaternion(q.x, q.y, q.z, q.w));
                var size = new UnityEngine.Vector3(R(0.06, 0.3), R(0.06, 0.2), R(0.06, 0.3));
                var box = new UnityEngine.Bounds(new UnityEngine.Vector3(R(-0.05, 0.05), R(-0.05, 0.05), R(-0.05, 0.05)), size);
                UnityEngine.Vector3 half = box.extents;
                // On a random face, 8 mm off it (BeltClear), anywhere along it.
                int axis = random.Next(3);
                float sign = random.Next(2) == 0 ? -1f : 1f;
                var local = new UnityEngine.Vector3(R(-half.x, half.x), R(-half.y, half.y), R(-half.z, half.z));
                local[axis] = sign * (half[axis] + 0.008f);
                var from = (UnityEngine.Vector3)toWorld.Invoke(frame, new object[] { box.center + local });
                // Anywhere within a belt's reach, kept out of the box as Place does.
                var end = new UnityEngine.Vector3(R(-0.4, 0.4), R(-0.4, 0.4), R(-0.4, 0.4));
                var to = (UnityEngine.Vector3)kept.Invoke(null, new object[] { (UnityEngine.Vector3)toWorld.Invoke(frame, new object[] { box.center + end }), frame, box });
                var path = new UnityEngine.Vector3[22];
                int points = (int)round.Invoke(null, new object[] { from, to, frame, box, path });
                if (points < 2 || (path[0] - from).magnitude > 1e-3f || (path[points - 1] - to).magnitude > 1e-3f)
                {
                    offEnds++;
                }
                if (points == 2)
                {
                    straight++;
                }
                for (int i = 1; i < points; i++)
                {
                    for (int s = 0; s <= 12; s++)
                    {
                        UnityEngine.Vector3 p = path[i - 1] + (path[i] - path[i - 1]) * (s / 12f);
                        UnityEngine.Vector3 d = (UnityEngine.Vector3)toLocal.Invoke(frame, new object[] { p }) - box.center;
                        if (Math.Abs(d.x) < half.x - 1e-3f && Math.Abs(d.y) < half.y - 1e-3f && Math.Abs(d.z) < half.z - 1e-3f)
                        {
                            inside++;
                            first = first ?? $"case {c}, {points} points, hop {i}: ({d.x:0.000}, {d.y:0.000}, {d.z:0.000}) in a box of half ({half.x:0.000}, {half.y:0.000}, {half.z:0.000})";
                        }
                    }
                }
            }
            Check(inside == 0, $"Belt fuzz: no point of {Cases} ways round the box is inside it" + (first != null ? $" ({inside} were; {first})" : ""));
            Check(offEnds == 0, $"Belt fuzz: every way starts and ends where asked ({offEnds} did not)");
            Check(straight < Cases, $"Belt fuzz: not every way was the straight line ({straight} of {Cases} were)");
        }

        /// <summary>
        /// A feed cover opens from anywhere its grab zone reaches (CoverLever, user 2026-11-05: "some MGS cant be opened"): on the QJB201's
        /// short cover, a palm on either side of the hinge lifted 12 cm turns it the opening way, about as far as on a long PKM cover.
        /// </summary>
        /// <summary>The bipod names read from the mods' bundles (2026-11-06), and nothing else a gun has.</summary>
        private static void BipodNameTests(System.Reflection.Assembly mod)
        {
            var field = mod.GetType("RavenfieldVR.Weapons.WeaponAnalyzer")?.GetField("BipodName", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Check(field != null, "Bipod: name rule found");
            if (field == null)
            {
                return;
            }
            var name = (System.Text.RegularExpressions.Regex)field.GetValue(null);
            Check(name.IsMatch("QJB201_Bipod_Left") && name.IsMatch("bipod_feet_base") && name.IsMatch("\u811a\u67b6" + "1"), "Bipod: named parts are found");
            Check(!name.IsMatch("Handguard") && !name.IsMatch("Stock") && !name.IsMatch("Barrel"), "Bipod: other parts are not");
        }

        /// <summary>A magazine fits its own gun and sister guns with the same part of the same size, and no other.</summary>
        private static void SisterMagazineTests(System.Reflection.Assembly mod)
        {
            Type data = mod.GetType("RavenfieldVR.Weapons.WeaponRigData");
            var takes = data?.GetMethod("TakesMagazineOf", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Check(takes != null, "Sister magazines: TakesMagazineOf found");
            if (takes == null)
            {
                return;
            }
            object Gun(string name, float length)
            {
                object d = Activator.CreateInstance(data);
                data.GetField("MagazineName").SetValue(d, name);
                data.GetField("MagBounds").SetValue(d, new UnityEngine.Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.03f, length, 0.08f)));
                return d;
            }
            bool Fits(object a, object b) => (bool)takes.Invoke(a, new[] { b });
            object a4 = Gun("HK416\u5f39\u5323", 0.2f), b4 = Gun("HK416\u5f39\u5323", 0.202f), drum = Gun("HK416\u5f39\u5323", 0.14f), other = Gun("AK Mag", 0.2f), none = Gun(null, 0.2f);
            Check(Fits(a4, a4) && Fits(a4, b4) && Fits(b4, a4), "Sister magazines: the same part fits a sister gun");
            Check(!Fits(a4, drum), "Sister magazines: a drum of the same name does not");
            Check(!Fits(a4, other) && !Fits(none, Gun(null, 0.2f)), "Sister magazines: another part, or a gun with no named part, does not");
        }

        /// <summary>Clip names from the mods' sound banks (read from the bundles, 2026-11-06): each goes to its own action.</summary>
        private static void CueNameTests(System.Reflection.Assembly mod)
        {
            Type names = mod.GetType("RavenfieldVR.Weapons.CueNames");
            var of = names?.GetMethod("Of", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var closing = names?.GetMethod("Closing", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Check(of != null && closing != null, "Cue names: CueNames found");
            if (of == null || closing == null)
            {
                return;
            }
            Func<string, string> said = n => of.Invoke(null, new object[] { n }).ToString();
            foreach (string n in new[] { "416F STANG MAG OUT", "Glock18C-GSpirit_ClipOut", "M4_ReloadNormalMagOut", "MINIMI BOX OUT", "PKM box OUT~1", "Hecate mag release",
                                         "191 MAG DROP", "QJB201_Mag_Unlock", "fly_smg_spray_drum_out", "HK416\u62c6\u5f39\u5323" + "1", "wfoly_pi_mike9_reload_\u62d4\u51fa" })
            {
                Check(said(n) == "MagOut", $"Cue names: '{n}' is the magazine coming out ({said(n)})");
            }
            foreach (string n in new[] { "95 MAG IN", "M4_ReloadNormalMagInsert", "Glock18C-GSpirit_ClipIn", "PKM BOX IN 0.6S~1", "fly_smg_spray_mag_in", "CZ Bren Mag Hit",
                                         "ars_MP9_mag_tap", "M4A1_reload_magin_v2_01", "QBZ192\u6309\u5f39\u5323", "wfoly_pi_mike9_reload_\u63d2\u5165" })
            {
                Check(said(n) == "MagIn", $"Cue names: '{n}' is the magazine going in ({said(n)})");
            }
            foreach (string n in new[] { "CZ Bren Pull", "ars_HK416_pull_release", "M1878 Break open", "BreakClose", "MINIMI R BOLT COME", "g36k_foley_charging_handle_release", "pump forward", "wfoly_sn_alpha50_\u62c9\u6813_01",
                                         "\u4e0a\u819b", "wfoly_ar_mcharlie_reload_\u7a7a\u6302\u91ca\u653e", "Renetti_reload_empty_xmagslrg_charge" })
            {
                Check(said(n) == "Slide", $"Cue names: '{n}' is the bolt ({said(n)})");
            }
            foreach (string n in new[] { "M1878 Break open Inspect", "Hecate bolt open inspect", "ADS Up", "Tuck In", "fly_smg_spray_inspect_pt1", "\u68c0\u89c6\u97f3\u6548 - Trim-[AudioTrimmer.com]", "AK-47_drop" })
            {
                Check(said(n) == "Other", $"Cue names: '{n}' is no action's ({said(n)})");
            }
            foreach (string n in new[] { "r2", "mg3_r2", "\u6362\u5f39", "sak12r2", "wfoly_sm_victor_reload_e", "magazine", "Magazine_clean" })
            {
                Check(said(n) == "Unknown", $"Cue names: '{n}' says nothing ({said(n)})");
            }
            foreach (string[] n in new[]
                     {
                         new[] { "MINIMI CAP UP A", "CoverUp" }, new[] { "PKM CAP UP~1", "CoverUp" }, new[] { "QJB201_Cap_Unlock", "CoverUp" },
                         new[] { "MINIMI CAP DOWN", "CoverDown" }, new[] { "PKM CAP DOWN~1", "CoverDown" }, new[] { "QJB201_Cap_Lock_2", "CoverDown" },
                         new[] { "MINIMI AMMO UP AND SHELL", "BeltOn" }, new[] { "PKM AMMO UP", "BeltOn" }, new[] { "QJB201_Belt_Deploy", "BeltOn" },
                         new[] { "MINIMI AMMO DOWN", "BeltOff" }, new[] { "PKM AMMO OUT 2~1", "BeltOff" }, new[] { "QJB201_Belt_Out", "BeltOff" },
                         new[] { "shell insert", "Shell" }, new[] { "ShellInsert1", "Shell" }, new[] { "m1014_load_first", "Shell" }, new[] { "ARS_M500_SideLoad", "Shell" }, new[] { "p01_ar_mike4_selectsemi_on", "Selector" },
                         new[] { "m4a1_foley_fire_select", "Selector" }, new[] { "\u5207\u6362\u5355\u53d1-[AudioTrimmer.com]", "Selector" }, new[] { "smg_dry_fire_01", "DryFire" },
                         new[] { "95 MAG KICK", "Knock" }, new[] { "C8 MAG KONCK", "Knock" }, new[] { "416f mag peng", "Knock" }, new[] { "QJB201_Box_Hip", "Knock" },
                         new[] { "ars_generic_AR_grab_3", "Grab" }, new[] { "AlphaAK_foley_hand_grab", "Grab" }, new[] { "\u0048K416\u63e1\u62a4\u6728", "Grab" },
                         new[] { "M240 GET MAG", "TakeMag" }, new[] { "get mag 2", "TakeMag" }, new[] { "Cloth mag take", "TakeMag" }, new[] { "C8 MAG RECYLE AND GET", "TakeMag" }
                     })
            {
                Check(said(n[0]) == n[1], $"Cue names: '{n[0]}' is {n[1]} ({said(n[0])})");
            }
            var allows = names.GetMethod("Allows", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Type kinds = mod.GetType("RavenfieldVR.Weapons.CueName"), sounds = mod.GetType("RavenfieldVR.Weapons.MechSound");
            Func<string, string, bool, bool> may = (name, kind, has) => (bool)allows.Invoke(null, new[] { Enum.Parse(kinds, name), Enum.Parse(sounds, kind), has });
            Check(may("Unknown", "MagOut", true) && may("MagIn", "MagIn", true) && may("Slide", "SlideForward", true), "Cue names: a clip goes to its own action, and an unnamed one anywhere");
            Check(!may("MagIn", "MagOut", true) && !may("Slide", "MagIn", true) && !may("Other", "MagOut", false), "Cue names: a clip named for another action, or for none, does not");
            Check(may("MagOut", "SlideBack", false), "Cue names: named for an action the gun does not have it may (the M1878's latch)");
            Check(may("CoverUp", "CoverOpen", true) && !may("CoverUp", "SlideBack", false), "Cue names: a cover's sound is the cover's alone");
            Check((bool)closing.Invoke(null, new object[] { "ARS_M500_PumpIn" }) && !(bool)closing.Invoke(null, new object[] { "ARS_M500_PumpOut" }), "Cue names: a pump going forward says so");
            Check((bool)closing.Invoke(null, new object[] { "MINIMI R BOLT GO" }) && (bool)closing.Invoke(null, new object[] { "wfoly_sn_alpha50_reload_\u7a7a\u4ed3\u67aa\u6813\u5173\u95ed" }), "Cue names: a bolt going home says so");
            Check(!(bool)closing.Invoke(null, new object[] { "MINIMI R BOLT COME" }) && !(bool)closing.Invoke(null, new object[] { "wfoly_sn_alpha50_\u62c9\u6813_01" }), "Cue names: a bolt pulled back does not");
        }

        private static void CoverScoreTests(System.Reflection.Assembly mod)
        {
            Type analyzer = mod.GetType("RavenfieldVR.Weapons.WeaponAnalyzer");
            var score = analyzer?.GetMethod("CoverScore", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Check(score != null, "Cover score: WeaponAnalyzer.CoverScore found");
            if (score == null)
            {
                return;
            }
            Func<string, float, float, float> rate = (name, turned, longest) => (float)score.Invoke(null, new object[] { name, turned, longest });
            // Measured on the bundles, 2026-11-05.
            Check(rate("QJB201_Cap", 72.7f, 0.133f) > rate("QJB201_Topcover_Latch", 90f, 0.033f), "Cover score: the QJB201's cover beats its latch");
            Check(rate("QJB201_Topcover_Latch", 90f, 0.033f) == 0f, "Cover score: a catch named after the cover is no cover");
            Check(rate("maximi_topcover", 120.6f, 0.2f) > rate("maximi_feedtray", 100f, 0.1f) * 0.9f, "Cover score: the MK46 keeps its cover");
            Check(rate("mg3_topcover", 95.8f, 0.15f) == 95.8f * 2f, "Cover score: a named cover of full length counts double");
            Check(rate("flap", 90f, 0.03f) < rate("receiver_top", 60f, 0.12f), "Cover score: a short part loses to a long one that turns less");
            Check(rate("flap", 90f, 0f) == 90f, "Cover score: a part without a mesh of its own is not rated down");
            Check(rate("Blockcover", 90f, 0.2f) > 0f, "Cover score: a word holding \"lock\" is no catch");
        }

        private static void CoverLeverTests(System.Reflection.Assembly mod)
        {
            Type lever = mod.GetType("RavenfieldVR.Weapons.CoverLever");
            System.Reflection.MethodInfo angle = lever?.GetMethod("Angle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(angle != null, "Cover lever: CoverLever.Angle found");
            if (angle == null)
            {
                return;
            }
            var axis = new UnityEngine.Vector3(1f, 0f, 0f);
            float Turn(UnityEngine.Vector3 pivot, UnityEngine.Vector3 grab, UnityEngine.Vector3 palm)
            {
                float from = (float)angle.Invoke(null, new object[] { axis, pivot, grab, palm });
                float to = (float)angle.Invoke(null, new object[] { axis, pivot, grab, palm + new UnityEngine.Vector3(0f, 0.12f, 0f) });
                return to - from;
            }
            // (Gun space, cm off the grip: z along the gun, y up. The hinge ahead of the grab point, as on all of them.)
            var qjbPivot = new UnityEngine.Vector3(0f, 0.136f, 0.243f);
            var qjbGrab = new UnityEngine.Vector3(0f, 0.146f, 0.219f);
            foreach (float along in new[] { -0.06f, 0f, 0.03f, 0.06f, 0.1f })
            {
                float turned = Turn(qjbPivot, qjbGrab, qjbGrab + new UnityEngine.Vector3(0f, 0.02f, along));
                Check(turned > 15f, $"Cover lever: a short cover's palm {along * 100f:0} cm along it, lifted 12 cm, turns it the opening way ({turned:0} degrees)");
            }
            var pkmPivot = new UnityEngine.Vector3(0f, 0.133f, 0.29f);
            var pkmGrab = new UnityEngine.Vector3(0f, 0.193f, 0.055f);
            float pkm = Turn(pkmPivot, pkmGrab, pkmGrab);
            Check(pkm > 20f && pkm < 40f, $"Cover lever: a long cover keeps its own lever ({pkm:0} degrees for 12 cm)");
            float none = (float)angle.Invoke(null, new object[] { axis, qjbGrab, qjbGrab, qjbGrab + new UnityEngine.Vector3(0f, 0.1f, 0f) });
            Check(!float.IsNaN(none), "Cover lever: a grab point on the hinge itself still gives an angle");
        }

        /// <summary>
        /// The user's list of 2026-11-04, what can be checked without the game: a belt gun's animator is told the new box's rounds with the bolt
        /// still back and the gun's own count 0 (the PKM's belt only comes back above ten), a pistol stays at 0 with its slide locked; a
        /// pouch that is only shown takes no notice of a hand ("make sure nothing else is applying like hand gestures").
        /// </summary>
        private static void UserListTests(System.Reflection.Assembly mod)
        {
            Type ammo = mod.GetType("RavenfieldVR.Weapons.AmmoState"), pouch = mod.GetType("RavenfieldVR.Weapons.PouchDisplay");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo rounds = ammo?.GetMethod("AnimatorRounds", flags), answers = pouch?.GetMethod("Answers", flags);
            Check(rounds != null && answers != null, "User's list: AnimatorRounds and Answers found");
            if (rounds == null || answers == null)
            {
                return;
            }
            int Rounds(bool belt, int box, bool chambered, bool locked, int gun) => (int)rounds.Invoke(null, new object[] { belt, box, chambered, locked, gun });
            bool Answers(bool feeds, bool empty, bool byHand) => (bool)answers.Invoke(null, new object[] { feeds, empty, byHand });
            Check(Rounds(true, 100, false, true, 0) == 100, "User's list: a new box in an emptied belt gun, bolt back, tells the animator its rounds");
            Check(Rounds(true, 40, true, false, 41) == 41, "User's list: a belt gun firing tells it the box and the chamber");
            Check(Rounds(false, 15, false, true, 0) == 0, "User's list: a pistol with its slide locked stays at 0 with a fresh magazine in");
            Check(Rounds(false, 15, true, false, 16) == 16, "User's list: any other gun tells the game's count");
            // The slide home on an empty chamber (2026-11-11): the animator is told 1, so a pistol that draws its slide back at 0 draws
            // it shut; not while it is caught back, not with rounds counted, not a belt gun.
            System.Reflection.MethodInfo home = ammo.GetMethod("AnimatorRoundsHome", flags);
            Check(home != null, "Gun logic: AmmoState.AnimatorRoundsHome found");
            if (home != null)
            {
                int Home(bool belt, int box, bool chambered, bool locked, int gun, bool homeOnEmpty) =>
                    (int)home.Invoke(null, new object[] { belt, box, chambered, locked, gun, homeOnEmpty });
                Check(Home(false, 0, false, false, 0, true) == 1, "Gun logic: the slide home on nothing tells the animator 1 (shut), not 0 (drawn back)");
                Check(Home(false, 0, false, true, 0, false) == 0, "Gun logic: the slide caught back stays at 0");
                Check(Home(false, 12, false, false, 12, true) == 12, "Gun logic: home on nothing with rounds in the magazine tells the count");
                Check(Home(true, 100, false, false, 0, true) == 100, "Gun logic: a belt gun tells its box as before");
            }
            Check(!Answers(false, true, false), "User's list: the gun away, not loading by hand: the pouch takes no notice of a hand");
            Check(!Answers(false, false, true), "User's list: a grenade in the hand: the pouch takes no notice of the other hand");
            Check(Answers(false, true, true), "User's list: the gun away, loading by hand: the pouch answers");
            Check(Answers(true, false, false), "User's list: a drawn gun: the pouch answers");
        }

        /// <summary>
        /// A round kept out of its box stays out end to end with the gun turned (BeltStrip.RoundBox, user 2026-11-04: "glitches through the
        /// mag but only if the mg is turned a little"): the box grown along the barrel, a round along the barrel from any kept-out middle.
        /// </summary>
        private static void BeltRoundEndsTests(System.Reflection.Assembly mod)
        {
            Type strip = mod.GetType("RavenfieldVR.Weapons.BeltStrip");
            Type pose = mod.GetType("RavenfieldVR.Runtime.RigidPose");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo grow = strip?.GetMethod("RoundBox", flags), kept = strip?.GetMethod("KeptOut", flags);
            Check(grow != null && kept != null && pose != null, "Belt round ends: RoundBox found");
            if (grow == null || kept == null || pose == null)
            {
                return;
            }
            var box = new UnityEngine.Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.1f, 0.14f, 0.2f));
            object frame = Activator.CreateInstance(pose, UnityEngine.Vector3.zero, new UnityEngine.Quaternion(0f, 0f, 0f, 1f));
            var mouth = new UnityEngine.Vector3(0f, 0.09f, 0f);
            bool allOut = true;
            int rounds = 0;
            for (int tilt = -30; tilt <= 30; tilt += 5)
            {
                // The barrel along the box's z, pitched and rolled as a gun turned a little in the hand.
                double a = tilt * Math.PI / 180.0;
                UnityEngine.Vector3 barrel = new UnityEngine.Vector3((float)(Math.Sin(a) * 0.3), (float)Math.Sin(a), (float)Math.Cos(a)).normalized;
                var grown = (UnityEngine.Bounds)grow.Invoke(null, new object[] { mouth, box, frame, barrel });
                for (float y = -0.06f; y <= 0.06f; y += 0.02f)
                {
                    foreach (float x in new[] { 0.049f, -0.049f })
                    {
                        var middle = (UnityEngine.Vector3)kept.Invoke(null, new object[] { new UnityEngine.Vector3(x, y, 0.09f), frame, grown });
                        foreach (float end in new[] { -0.031f, 0.031f })
                        {
                            UnityEngine.Vector3 tip = middle + barrel * end;
                            allOut &= Math.Abs(tip.x) >= box.extents.x || Math.Abs(tip.y) >= box.extents.y || Math.Abs(tip.z) >= box.extents.z;
                            rounds++;
                        }
                    }
                }
            }
            Check(allOut && rounds > 100, $"Belt round ends: with the gun turned up to 30 degrees a round's head and tip stay out of the box ({rounds} ends)");
            var atEnd = (UnityEngine.Bounds)grow.Invoke(null, new object[] { new UnityEngine.Vector3(0f, 0f, 0.105f), box, frame, new UnityEngine.Vector3(0f, 0f, 1f) });
            Check(atEnd.extents == box.extents, "Belt round ends: a belt starting inside the grown box (a mouth on the box's end) keeps the box as it is");
        }

        /// <summary>
        /// A held belt whose line runs through its box goes round it in one piece (BeltStrip.PathRound, user 2026-11-03: "magbelt is getting
        /// split"): from the top of a 30 x 10 x 17 cm box to a point under it and to one past its far end, every point of the way stays out
        /// of the box, and two rounds a pitch apart along it are never further apart than that.
        /// </summary>
        private static void BeltRoundBoxTests(System.Reflection.Assembly mod)
        {
            Type strip = mod.GetType("RavenfieldVR.Weapons.BeltStrip");
            Type pose = mod.GetType("RavenfieldVR.Runtime.RigidPose");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo round = strip?.GetMethod("PathRound", flags), along = strip?.GetMethod("PointAlong", flags), length = strip?.GetMethod("PathLength", flags);
            Check(round != null && along != null && length != null && pose != null, "Belt round the box: PathRound found");
            if (round == null || along == null || length == null || pose == null)
            {
                return;
            }
            object frame = Activator.CreateInstance(pose, new UnityEngine.Vector3(0.4f, 1.2f, -0.3f), new UnityEngine.Quaternion(0f, 0f, 0f, 1f));
            var offset = new UnityEngine.Vector3(0.4f, 1.2f, -0.3f);
            var box = new UnityEngine.Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.3f, 0.1f, 0.17f));
            foreach (UnityEngine.Vector3 end in new[] { new UnityEngine.Vector3(0f, -0.2f, 0f), new UnityEngine.Vector3(0.3f, -0.06f, 0.02f) })
            {
                var path = new UnityEngine.Vector3[22];
                UnityEngine.Vector3 from = offset + new UnityEngine.Vector3(0f, 0.058f, 0f), to = offset + end;
                int points = (int)round.Invoke(null, new object[] { from, to, frame, box, path });
                float total = (float)length.Invoke(null, new object[] { path, points });
                bool outside = true, joined = true;
                UnityEngine.Vector3 last = from;
                for (float s = 0f; s <= total; s += 0.005f)
                {
                    var at = (UnityEngine.Vector3)along.Invoke(null, new object[] { path, points, s });
                    UnityEngine.Vector3 local = at - offset;
                    outside &= Math.Abs(local.x) > 0.15f + 0.005f || Math.Abs(local.y) > 0.05f + 0.005f || Math.Abs(local.z) > 0.085f + 0.005f;
                    joined &= (at - last).magnitude < 0.0051f;
                    last = at;
                }
                Check(points >= 3 && (path[0] - from).magnitude < 1e-4f && (path[points - 1] - to).magnitude < 1e-4f, $"Belt round the box: a way of {points} points from the mouth to the hand");
                Check(outside && joined, $"Belt round the box: {total * 100f:0} cm, in one piece and out of the box all the way (to {end})");
            }
            // A hanging belt: over the box's side and down clear of it stays a curve; straight through it (the gun tilted) goes round.
            System.Reflection.MethodInfo curve = strip.GetMethod("CurveInBox", flags);
            Check(curve != null, "Belt round the box: CurveInBox found");
            if (curve != null)
            {
                UnityEngine.Vector3 mouth = offset + new UnityEngine.Vector3(0.14f, 0.058f, 0f), none = UnityEngine.Vector3.zero; // (near the box's end)
                bool In(UnityEngine.Vector3 bend, UnityEngine.Vector3 span) => (bool)curve.Invoke(null, new object[] { mouth, bend, span, none, frame, box, 0.01f });
                Check(!In(new UnityEngine.Vector3(0.06f, 0f, 0f), new UnityEngine.Vector3(0.08f, -0.25f, 0f)), "Belt round the box: hanging over the side it stays a curve");
                Check(In(none, new UnityEngine.Vector3(0f, -0.25f, 0f)), "Belt round the box: hanging through the box it goes round");
            }
        }

        /// <summary>
        /// A long gun's magazine taken off the well's line at the mouth flies round under the well only when it has to (user, 2026-11-03:
        /// "mags ... flying in the air"): pulled straight down it eases straight to the hand; turned at the mouth with the hand barely below
        /// it, a corner would come up through the mouth, and it goes round. Far aside, it is no longer under the well at all.
        /// </summary>
        private static void StraightOffLineTests(System.Reflection.Assembly mod)
        {
            Type prop = mod.GetType("RavenfieldVR.Weapons.MagazineProp");
            Type pose = mod.GetType("RavenfieldVR.Runtime.RigidPose");
            System.Reflection.MethodInfo cuts = prop?.GetMethod("StraightCutsMouth", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(cuts != null && pose != null, "Off the line: StraightCutsMouth found");
            if (cuts == null || pose == null)
            {
                return;
            }
            // A magazine 20 cm long, its tip at its pivot, going in along +y; on the line with its tip at the mouth (the origin).
            var up = new UnityEngine.Vector3(0f, 1f, 0f);
            var q0 = new UnityEngine.Quaternion(0f, 0f, 0f, 1f);
            float s = (float)Math.Sin(Math.PI / 180 * 25), c = (float)Math.Cos(Math.PI / 180 * 25);
            var turned = new UnityEngine.Quaternion(0f, 0f, s, c); // 50 degrees about z
            object from = Activator.CreateInstance(pose, UnityEngine.Vector3.zero, q0);
            bool Cuts(UnityEngine.Vector3 at, UnityEngine.Quaternion rot) => (bool)cuts.Invoke(null, new[]
            {
                from, Activator.CreateInstance(pose, at, rot), UnityEngine.Vector3.zero, up, UnityEngine.Vector3.zero, up, 0.03f, 0.012f
            });
            Check(!Cuts(new UnityEngine.Vector3(0f, -0.1f, 0f), q0), "Off the line: pulled straight down it eases straight to the hand");
            Check(!Cuts(new UnityEngine.Vector3(0.01f, -0.2f, 0f), turned), "Off the line: pulled well down while turning it clears the mouth");
            Check(Cuts(new UnityEngine.Vector3(0.01f, -0.005f, 0f), turned), "Off the line: turned at the mouth a corner comes up through it, and it goes round");
            Check(!Cuts(new UnityEngine.Vector3(0.5f, 0f, 0f), q0), "Off the line: straight aside and unturned it stays at the mouth's level");
            System.Reflection.MethodInfo shaped = prop.GetMethod("RoundShaped", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, new[] { typeof(UnityEngine.Vector3) }, null);
            Check(shaped != null, "Round shape: RoundShaped found");
            if (shaped != null)
            {
                bool Shaped(float x, float y, float z) => (bool)shaped.Invoke(null, new object[] { new UnityEngine.Vector3(x, y, z) });
                Check(Shaped(0.0095f, 0.057f, 0.0095f) && Shaped(0.03f, 0.0095f, 0.0095f), "Round shape: a rifle's round and a pistol's");
                Check(!Shaped(0.065f, 0.008f, 0.025f) && !Shaped(0.05f, 0.02f, 0.01f) && !Shaped(0.03f, 0.2f, 0.09f), "Round shape: a base plate, a follower and a magazine are not");
            }
            // A round's cross-section is round (Casings.RoundSection): the FNX-45's 3.5 cm follower plate passed RoundShaped and its
            // fired cases were cut from it (user, 2026-12-03).
            System.Reflection.MethodInfo section = mod.GetType("RavenfieldVR.Weapons.Casings")?.GetMethod("RoundSection", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(section != null, "Round section: RoundSection found");
            if (section != null)
            {
                bool Section(float x, float y, float z) => (bool)section.Invoke(null, new object[] { new UnityEngine.Vector3(x, y, z) });
                Check(Section(0.0095f, 0.057f, 0.0095f) && Section(0.011f, 0.031f, 0.0105f), "Round section: a rifle's round and a pistol's are round across");
                Check(!Section(0.012f, 0.035f, 0.003f) && !Section(0.004f, 0.03f, 0.012f), "Round section: a follower plate and a magazine lip are flat");
            }
            System.Reflection.MethodInfo tilted = mod.GetType("RavenfieldVR.Weapons.Casings")?.GetMethod("TiltedRoundShaped", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(tilted != null, "Tilted round: TiltedRoundShaped found");
            if (tilted != null)
            {
                bool Tilted(float x, float y, float z) => (bool)tilted.Invoke(null, new object[] { new UnityEngine.Vector3(x, y, z) });
                Check(Tilted(0.0137f, 0.0351f, 0.0235f), "Tilted round: the FNX-45's .45 round lying nose up in its magazine");
                Check(!Tilted(0.023f, 0.096f, 0.196f) && !Tilted(0.03f, 0.035f, 0.03f), "Tilted round: a magazine and a cube are not");
            }
            System.Reflection.MethodInfo solve = mod.GetType("RavenfieldVR.Weapons.WeaponAnalyzer")?.GetMethod("SolvePin", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(solve != null, "Crane pin: SolvePin found");
            if (solve != null)
            {
                // A cylinder 3 cm right of and 2 cm above a pin along the bore (z), swung 80 degrees out about it.
                UnityEngine.Vector3 p = new UnityEngine.Vector3(0.01f, -0.02f, 0.05f), n = UnityEngine.Vector3.forward;
                UnityEngine.Vector3 x0 = p + new UnityEngine.Vector3(0.03f, 0.02f, 0f);
                float c80 = (float)System.Math.Cos(80.0 * System.Math.PI / 180.0), s80 = (float)System.Math.Sin(80.0 * System.Math.PI / 180.0);
                UnityEngine.Vector3 r0 = x0 - p;
                UnityEngine.Vector3 x1 = p + new UnityEngine.Vector3(c80 * r0.x - s80 * r0.y, s80 * r0.x + c80 * r0.y, r0.z); // (AngleAxis is an engine call)
                object[] a = { x0, x1, n, 80f, null };
                bool ok = (bool)solve.Invoke(null, a);
                Check(ok && UnityEngine.Vector3.Distance((UnityEngine.Vector3)a[4], p) < 1e-4f, "Crane pin: the pin of an 80 degree swing is found");
                object[] still = { x0, x0, n, 80f, null };
                Check(!(bool)solve.Invoke(null, still), "Crane pin: a part turning in place has no pin apart");
                object[] small = { x0, x1, n, 10f, null };
                Check(!(bool)solve.Invoke(null, small), "Crane pin: a small turn is not solved");
            }
        }

        /// <summary>
        /// The slowed hand's step (VRHand.SpringStep, Hands in slow motion: Slowed): a 30 cm jump of the controller at the game's 0.2
        /// at 90 fps is followed without overshoot, never faster than 10 m/s of game time, under half way after 0.1 s of real time and
        /// all but there after 1.5 s; at full speed it is there within a quarter second.
        /// </summary>
        private static void SlowedHandTests(System.Reflection.Assembly mod)
        {
            Type hand = mod.GetType("RavenfieldVR.Rig.VRHand");
            System.Reflection.MethodInfo step = hand?.GetMethod("SpringStep", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(step != null, "Slowed hand: SpringStep found");
            if (step == null)
            {
                return;
            }
            UnityEngine.Vector3 target = new UnityEngine.Vector3(0.3f, 0f, 0f);
            float Run(float scale, int frames, out bool overshot, out float fastest)
            {
                UnityEngine.Vector3 p = UnityEngine.Vector3.zero, v = UnityEngine.Vector3.zero;
                overshot = false;
                fastest = 0f;
                for (int i = 0; i < frames; i++)
                {
                    object[] args = { p, v, target, (1f / 90f) * scale };
                    p = (UnityEngine.Vector3)step.Invoke(null, args);
                    v = (UnityEngine.Vector3)args[1];
                    overshot |= p.x > 0.3001f;
                    fastest = Math.Max(fastest, v.magnitude);
                }
                return p.x / 0.3f;
            }
            float early = Run(0.2f, 9, out bool o1, out float f1), late = Run(0.2f, 135, out bool o2, out float f2), full = Run(1f, 23, out bool o3, out float f3);
            Check(early < 0.5f && late > 0.9f && !o1 && !o2, $"Slowed hand: at 0.2 a 30 cm move is {early * 100f:0}% after 0.1 s and {late * 100f:0}% after 1.5 s, no overshoot");
            Check(full > 0.95f && !o3, $"Slowed hand: at full speed {full * 100f:0}% after 0.25 s");
            Check(Math.Max(f1, Math.Max(f2, f3)) <= 10.001f, $"Slowed hand: never over 10 m/s of game time ({Math.Max(f1, Math.Max(f2, f3)):0.00})");
            object[] zero = { UnityEngine.Vector3.zero, UnityEngine.Vector3.zero, target, 0f };
            Check((UnityEngine.Vector3)step.Invoke(null, zero) == UnityEngine.Vector3.zero, "Slowed hand: a zero time step does not move it (no NaN)");

            // Slow motion over with the hand moving at 1 m/s: followed in the world (as it was) it trails the controller by about
            // 10 cm and never lets go; its offset on the same spring (CatchUp) is under the 2 mm release within half a second.
            UnityEngine.Vector3 hand0 = UnityEngine.Vector3.zero, vel0 = UnityEngine.Vector3.zero, off = new UnityEngine.Vector3(-0.3f, 0f, 0f), offVel = UnityEngine.Vector3.zero;
            float dt = 1f / 90f;
            for (int i = 0; i < 45; i++)
            {
                UnityEngine.Vector3 controller = new UnityEngine.Vector3((i + 1) * dt, 0f, 0f);
                object[] world = { hand0, vel0, controller, dt };
                hand0 = (UnityEngine.Vector3)step.Invoke(null, world);
                vel0 = (UnityEngine.Vector3)world[1];
                object[] own = { off, offVel, UnityEngine.Vector3.zero, dt };
                off = (UnityEngine.Vector3)step.Invoke(null, own);
                offVel = (UnityEngine.Vector3)own[1];
            }
            float trail = 45 * dt - hand0.x;
            Check(trail > 0.05f && off.magnitude < 0.002f,
                  $"Slowed hand: catching up while moving at 1 m/s, in the world it still trails {trail * 100f:0.0} cm after 0.5 s, by its own offset {off.magnitude * 1000f:0.00} mm");
        }

        /// <summary>
        /// An empty hand pushing a loose magazine (HandBody.Pushed): a slow reach (0.3 m/s) passes, a tap (2 m/s) gives the magazine the
        /// hand's speed along the contact, a hand moving away pushes nothing, and a magazine never leaves faster than the hand.
        /// </summary>
        private static void HandPushTests(System.Reflection.Assembly mod)
        {
            Type body = mod.GetType("RavenfieldVR.Weapons.HandBody");
            System.Reflection.MethodInfo pushed = body?.GetMethod("Pushed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(pushed != null, "Hand push: Pushed found");
            if (pushed == null)
            {
                return;
            }
            bool P(UnityEngine.Vector3 hand, UnityEngine.Vector3 mag, UnityEngine.Vector3 normal, out UnityEngine.Vector3 v)
            {
                object[] args = { hand, mag, normal, 0.5f, null };
                bool r = (bool)pushed.Invoke(null, args);
                v = (UnityEngine.Vector3)args[4];
                return r;
            }
            UnityEngine.Vector3 x = new UnityEngine.Vector3(1f, 0f, 0f), z = new UnityEngine.Vector3(0f, 0f, 1f);
            Check(!P(x * 0.3f, UnityEngine.Vector3.zero, x, out _), "Hand push: a slow reach (0.3 m/s) does not push");
            Check(P(x * 2f, UnityEngine.Vector3.zero, x, out UnityEngine.Vector3 tap) && Math.Abs(tap.x - 2f) < 0.01f, $"Hand push: a 2 m/s tap gives it 2 m/s along the contact ({tap.x:0.00})");
            Check(!P(x * -2f, UnityEngine.Vector3.zero, x, out _), "Hand push: a hand moving away pushes nothing");
            bool swept = P(x * 2f + z * 3f, UnityEngine.Vector3.zero, x, out UnityEngine.Vector3 sweep);
            Check(swept && sweep.magnitude <= (x * 2f + z * 3f).magnitude + 0.001f && sweep.z > 0f && sweep.z < 3f,
                  $"Hand push: a sweep drags it a little and never faster than the hand ({sweep.magnitude:0.00} of {(x * 2f + z * 3f).magnitude:0.00} m/s)");
            Check(!P(x * 2f, x * 1.8f, x, out _), "Hand push: a magazine already moving away almost as fast is not pushed again");
        }

        /// <summary>
        /// Every mod class's static initializer runs (a regex that does not compile threw in WeaponOverrides' on first use and
        /// broke every weapon's analysis: the user's play of 2026-10-28), and the overrides' key pattern finds a file's keys.
        /// Classes whose initializer needs the running game (Unity objects, BepInEx paths) are skipped by what they throw.
        /// </summary>
        private static void StaticInitTests(System.Reflection.Assembly mod)
        {
            int run = 0;
            var broken = new System.Collections.Generic.List<string>();
            foreach (Type t in mod.GetTypes())
            {
                if (t.IsGenericTypeDefinition || t.TypeInitializer == null)
                {
                    continue;
                }
                try
                {
                    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                    run++;
                }
                catch (TypeInitializationException e)
                {
                    Exception inner = e.InnerException;
                    // Only what is wrong in the mod's own code: a pattern, a format, a bad cast, an index (not the engine missing).
                    if (inner is ArgumentException || inner is FormatException || inner is InvalidCastException || inner is IndexOutOfRangeException
                        || inner is NullReferenceException && inner.StackTrace != null && !inner.StackTrace.Contains("UnityEngine"))
                    {
                        broken.Add(t.FullName + ": " + inner.GetType().Name + " " + inner.Message);
                    }
                }
                catch (Exception)
                {
                    // (the engine or BepInEx not there offline)
                }
            }
            Check(broken.Count == 0, $"Static initializers: {run} run, none broken{(broken.Count > 0 ? ": " + string.Join("; ", broken.ToArray()) : "")}");
            Type overrides = mod.GetType("RavenfieldVR.Weapons.WeaponOverrides");
            var key = overrides?.GetField("Key", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as System.Text.RegularExpressions.Regex;
            Check(key != null, "Weapon overrides: the key pattern compiles");
            if (key != null)
            {
                var found = new System.Collections.Generic.List<string>();
                foreach (System.Text.RegularExpressions.Match m in key.Matches("{\"weapons\": [{\"match\": \"AK-47\", \"slidetravel\" : 0.05}]}"))
                {
                    found.Add(m.Groups[1].Value);
                }
                Check(string.Join(",", found.ToArray()) == "weapons,match,slidetravel", $"Weapon overrides: the key pattern finds the file's keys ({string.Join(",", found.ToArray())})");
            }
        }

        /// <summary>
        /// The frame rate hold's last step, the render scale, only when the GPU is the cause (GraphicsPresets.RenderScaleHelps): the
        /// user's CPU-bound Medium (GPU 3.3 ms of 11.1) kept its full scale, a GPU near the budget lowers it, hysteresis between.
        /// </summary>
        private static void RenderScaleHoldTests(System.Reflection.Assembly mod)
        {
            Type presets = mod.GetType("RavenfieldVR.Core.GraphicsPresets");
            System.Reflection.MethodInfo helps = presets?.GetMethod("RenderScaleHelps", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(helps != null, "Render scale hold: RenderScaleHelps found");
            if (helps == null)
            {
                return;
            }
            bool H(float gpu, float budget, bool taken) => (bool)helps.Invoke(null, new object[] { gpu, budget, taken });
            Check(!H(3.3f, 11.1f, false), "Render scale hold: GPU 3.3 of 11.1 ms (the user's Medium) is CPU-bound, the scale kept");
            Check(H(9.5f, 11.1f, false), "Render scale hold: GPU 9.5 of 11.1 ms lowers the scale");
            Check(H(6f, 11.1f, true) && !H(6f, 11.1f, false), "Render scale hold: 6 of 11.1 ms keeps a lowered scale but does not lower it (hysteresis)");
            Check(!H(4.5f, 11.1f, true), "Render scale hold: 4.5 of 11.1 ms gives a lowered scale back");
            Check(H(-1f, 11.1f, false) && H(3f, 0f, false), "Render scale hold: the GPU not timed (or no budget yet) lowers it as before");
            System.Reflection.MethodInfo scale = presets.GetMethod("CabinScale", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            System.Reflection.MethodInfo room = presets.GetMethod("CabinRoom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(scale != null && room != null, "Sharper cabin: CabinScale and CabinRoom found");
            if (scale == null || room == null)
            {
                return;
            }
            float S(float s) => (float)scale.Invoke(null, new object[] { s });
            bool R(float g, float b) => (bool)room.Invoke(null, new object[] { g, b });
            Check(Math.Abs(S(1.2f) - 1.44f) < 1e-4f, "Sharper cabin: Ultra's 1.2 drawn at 1.44 in a cabin");
            Check(Math.Abs(S(1.5f) - 1.6f) < 1e-4f && Math.Abs(S(1.8f) - 1.8f) < 1e-4f, "Sharper cabin: at most 1.6, and never under the setting's own (1.8 stays 1.8)");
            Check(R(3.5f, 11.1f) && !R(6f, 11.1f), "Sharper cabin: the user's 3.5 of 11.1 ms has room, 6 of 11.1 has not");
            Check(!R(-1f, 11.1f) && !R(2f, 0f), "Sharper cabin: an untimed GPU or no budget yet: no boost");
            Type rig = mod.GetType("RavenfieldVR.Rig.VRRig");
            System.Reflection.MethodInfo settle = rig?.GetMethod("SettleTakes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(settle != null, "Seat settle: SettleTakes found");
            if (settle == null)
            {
                return;
            }
            bool T(float moved, float turned, float yaw, float? hands) => (bool)settle.Invoke(null, new object[] { moved, turned, yaw, hands });
            Check(!T(0.05f, 10f, 0f, 0f), "Seat settle: 5 cm and 10 deg from the taken pose: kept");
            Check(T(0.02f, 60f, 0f, 5f), "Seat settle: looked at the door (60 deg) as the seat was taken, now ahead toward the hands: taken");
            Check(!T(0.02f, 60f, 70f, 0f), "Seat settle: a still look 70 deg aside of the hands: not taken");
            Check(T(0.15f, 5f, 350f, 10f), "Seat settle: 15 cm back, facing the hands across north (350 vs 10 deg): taken");
            Check(T(0.02f, 40f, 30f, null), "Seat settle: no hands known: taken by the distance alone");
        }

        /// <summary>
        /// The snapped rack points' cache file (BoltPiece.SnappedRackPoints): a point written and read back is the same to the bit,
        /// on a German Windows too (a comma for the decimal point broke such files before: the frames file of tools/flashfilm.py).
        /// </summary>
        private static void RackPointFileTests(System.Reflection.Assembly mod)
        {
            Type points = mod.GetType("RavenfieldVR.Weapons.SnappedRackPoints");
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo format = points?.GetMethod("Format", any), parse = points?.GetMethod("Parse", any);
            Check(format != null && parse != null, "Rack points file: Format and Parse found");
            if (format == null || parse == null)
            {
                return;
            }
            System.Globalization.CultureInfo before = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                var rng = new Random(7);
                bool same = true;
                string seen = "";
                for (int i = 0; i < 200 && same; i++)
                {
                    var v = new UnityEngine.Vector3((float)(rng.NextDouble() - 0.5) * 0.7f, (float)(rng.NextDouble() - 0.5) * 0.3f, (float)rng.NextDouble() * 1e-3f);
                    string text = (string)format.Invoke(null, new object[] { v });
                    object[] args = { text, null };
                    bool ok = (bool)parse.Invoke(null, args);
                    var back = (UnityEngine.Vector3)args[1];
                    same = ok && BitConverter.ToInt32(BitConverter.GetBytes(back.x), 0) == BitConverter.ToInt32(BitConverter.GetBytes(v.x), 0)
                           && BitConverter.ToInt32(BitConverter.GetBytes(back.y), 0) == BitConverter.ToInt32(BitConverter.GetBytes(v.y), 0)
                           && BitConverter.ToInt32(BitConverter.GetBytes(back.z), 0) == BitConverter.ToInt32(BitConverter.GetBytes(v.z), 0);
                    seen = text;
                }
                Check(same && !seen.Contains(","), $"Rack points file: 200 points read back to the bit under de-DE, written with points not commas (last '{seen}')");
                object[] bad = { "0.1 0.2", null };
                Check(!(bool)parse.Invoke(null, bad), "Rack points file: a line with two numbers is no point");
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = before;
            }
        }

        /// <summary>
        /// The headset notice's text is broken into short lines by hand (a TextMesh does not wrap): no line past the width unless
        /// one word is, every word kept in order, and a break of the message's own starting the count again.
        /// </summary>
        private static void NoticeWrapTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo wrap = mod.GetType("RavenfieldVR.UI.HeadNotice")?.GetMethod("Wrap",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(wrap != null, "Head notice: HeadNotice.Wrap found");
            if (wrap == null)
            {
                return;
            }
            string W(string s, int width) => (string)wrap.Invoke(null, new object[] { s, width });
            const string message = "Controller input did not start: SteamVR rejected the controller bindings (InvalidParam). Restart SteamVR, then the game.";
            string wrapped = W(message, 48);
            bool short_ = true;
            foreach (string line in wrapped.Split('\n'))
            {
                short_ &= line.Length <= 48;
            }
            Check(short_ && wrapped.Contains("\n"), "Head notice: a long message is broken into lines of at most 48 characters");
            Check(wrapped.Replace('\n', ' ') == message, "Head notice: every word kept, in order, one space or break between");
            Check(W("abcdefghijklmnopqrstuvwxyz", 10) == "abcdefghijklmnopqrstuvwxyz", "Head notice: a word longer than the width stays whole");
            Check(W("one two\nthree four five", 12) == "one two\nthree four\nfive", $"Head notice: the message's own break starts the count again (got {W("one two\nthree four five", 12).Replace("\n", "|")})");
        }

        /// <summary>
        /// An infinite-magazine gun (the game's ammo -1) is classed NoAmmo with the tools but is no tool: it is aimed down, measured
        /// and its shape fitted as a gun (round 4 of 2026-10-28).
        /// </summary>
        private static void ToolClassTests(System.Reflection.Assembly mod)
        {
            Type dataType = mod.GetType("RavenfieldVR.Weapons.WeaponRigData");
            Type actionType = mod.GetType("RavenfieldVR.Weapons.ActionType");
            System.Reflection.PropertyInfo isTool = dataType?.GetProperty("IsTool");
            Check(isTool != null && actionType != null, "Tools: WeaponRigData.IsTool found");
            if (isTool == null || actionType == null)
            {
                return;
            }
            bool Tool(string action, bool infinite)
            {
                object d = Activator.CreateInstance(dataType);
                dataType.GetField("Action").SetValue(d, Enum.Parse(actionType, action));
                dataType.GetField("InfiniteAmmo").SetValue(d, infinite);
                return (bool)isTool.GetValue(d);
            }
            Check(Tool("NoAmmo", false) && Tool("Melee", false) && Tool("Throwable", false), "Tools: a tool with no ammo, a blade and a throwable are tools");
            Check(!Tool("NoAmmo", true), "Tools: an infinite-magazine gun (NoAmmo, ammo -1) is not a tool");
            Check(!Tool("SelfLoading", false) && !Tool("Manual", false), "Tools: guns with magazines are not tools");
        }

        /// <summary>
        /// GunVolume keeps each view's rotation as a matrix (GunVolume.Rot3) and turns points with it inline: it must land on the
        /// very float bits Unity's Quaternion * Vector3 gives, or the solid tests (gloves, magazines) would change by a texel at
        /// the edges. 2000 random rotations and points, every component compared bit for bit.
        /// </summary>
        private static void VolumeRotationTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                                                      | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            Type rot = mod.GetType("RavenfieldVR.Weapons.GunVolume")?.GetNestedType("Rot3", all);
            System.Reflection.MethodInfo of = rot?.GetMethod("Of", all);
            Check(of != null, "Volume rotation: GunVolume.Rot3.Of found");
            if (of == null)
            {
                return;
            }
            float F(object m, string name) => (float)rot.GetField(name, all).GetValue(m);
            var rng = new Random(5);
            float R() => (float)(rng.NextDouble() * 2 - 1);
            int differ = 0;
            for (int i = 0; i < 2000; i++)
            {
                float x = R(), y = R(), z = R(), w = R(), n = (float)Math.Sqrt(x * x + y * y + z * z + w * w);
                var q = new UnityEngine.Quaternion(x / n, y / n, z / n, w / n);
                var p = new UnityEngine.Vector3(R() * 0.3f, R() * 0.3f, R() * 0.3f);
                object m = of.Invoke(null, new object[] { q });
                float px = F(m, "M00") * p.x + F(m, "M01") * p.y + F(m, "M02") * p.z;
                float py = F(m, "M10") * p.x + F(m, "M11") * p.y + F(m, "M12") * p.z;
                float pz = F(m, "M20") * p.x + F(m, "M21") * p.y + F(m, "M22") * p.z;
                UnityEngine.Vector3 u = q * p;
                if (BitConverter.ToInt32(BitConverter.GetBytes(px), 0) != BitConverter.ToInt32(BitConverter.GetBytes(u.x), 0)
                    || BitConverter.ToInt32(BitConverter.GetBytes(py), 0) != BitConverter.ToInt32(BitConverter.GetBytes(u.y), 0)
                    || BitConverter.ToInt32(BitConverter.GetBytes(pz), 0) != BitConverter.ToInt32(BitConverter.GetBytes(u.z), 0))
                {
                    differ++;
                }
            }
            Check(differ == 0, $"Volume rotation: the matrix turns points to Quaternion * Vector3's own float bits ({differ} of 2000 differ)");
        }

        /// <summary>
        /// Haptics keep the strongest pulse playing (VRInput.HapticAllowed, Boneworks' haptic stack): a 1 cm rack tick does not
        /// cut the slide's click short, a stronger pulse takes over, and once a pulse is over anything plays.
        /// </summary>
        private static void HapticPriorityTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo allowed = mod.GetType("RavenfieldVR.Input.VRInput")?.GetMethod("HapticAllowed",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Check(allowed != null, "Haptic priority: VRInput.HapticAllowed found");
            if (allowed == null)
            {
                return;
            }
            bool Allowed(float now, float amp, float until, float running) => (bool)allowed.Invoke(null, new object[] { now, amp, until, running });
            Check(!Allowed(1.00f, 0.35f, 1.03f, 0.6f), "Haptic priority: a rack tick does not cut the slide's click short");
            Check(Allowed(1.00f, 0.9f, 1.03f, 0.6f), "Haptic priority: a stronger pulse takes over a weaker one");
            Check(Allowed(1.05f, 0.15f, 1.03f, 0.6f), "Haptic priority: once a pulse is over, a weak one plays");
            Check(Allowed(1.00f, 0.35f, 1.04f, 0.35f), "Haptic priority: rack ticks of the same strength follow each other");

            // One controller dropping out alone (VRInput.HandButton): its buttons go through the gap as the whole input's do.
            System.Reflection.MethodInfo button = mod.GetType("RavenfieldVR.Input.VRInput")?.GetMethod("HandButton",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Check(button != null, "Hand dropout: VRInput.HandButton found");
            if (button == null)
            {
                return;
            }
            bool Button(bool alive, bool raw, bool was, float since, bool suppress, out bool pressed, out bool released)
            {
                object[] a = { alive, raw, was, since, suppress, false, false };
                bool held = (bool)button.Invoke(null, a);
                pressed = (bool)a[5];
                released = (bool)a[6];
                return held;
            }
            bool h = Button(true, true, false, 0f, false, out bool p, out bool r);
            Check(h && p && !r, "Hand dropout: a button pressed on a live hand is held and pressed");
            h = Button(true, false, true, 0f, false, out p, out r);
            Check(!h && !p && r, "Hand dropout: let go on a live hand it is released");
            h = Button(false, false, true, 0.2f, false, out p, out r);
            Check(h && !p && !r, "Hand dropout: a held grip is kept through a 0.2 s dropout (the gun is not dropped)");
            h = Button(false, false, true, 0.6f, false, out p, out r);
            Check(!h && !p && !r, "Hand dropout: after 0.6 s it counts as let go, with no release edge");
            h = Button(true, true, false, 0f, true, out p, out r);
            Check(h && !p && !r, "Hand dropout: still down when the hand is back, it is not pressed again");
            h = Button(true, true, false, 0f, false, out p, out r);
            Check(h && p, "Hand dropout: pressed anew after the hand is back, it is a press");
            h = Button(false, false, false, 0.2f, false, out p, out r);
            Check(!h && !p && !r, "Hand dropout: a button up stays up through a dropout");
        }

        /// <summary>
        /// The drawn hand's contact with the gun (GloveSweep.Shift, Boneworks' physics hand): a 3 cm ball for the glove against
        /// boxes for the gun, shifts from where the tracked hand puts it. A swipe through a thin receiver in one frame stays on the
        /// near side, a hand pushed 10 cm deep stays at the surface, a clear hand is followed exactly, a diagonal push slides up
        /// the wall, fingers closed a few millimetres into the gun are freed on their own side, and a hand far past the gun lets
        /// the glove go to it (user, 2026-10-23: hands glitch through the gun with enough force, or on a double-magazine reload).
        /// </summary>
        private static void GloveSweepTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo shift = mod.GetType("RavenfieldVR.Rig.GloveSweep")?.GetMethod("Shift",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Check(shift != null, "Glove sweep: GloveSweep.Shift found");
            if (shift == null)
            {
                return;
            }
            const float R = 0.03f;
            var axes = new[] { new UnityEngine.Vector3(1f, 0f, 0f), new UnityEngine.Vector3(0f, 1f, 0f), new UnityEngine.Vector3(0f, 0f, 1f) };
            // The glove (a ball round the tracked hand plus the shift) against a box min..max.
            Func<UnityEngine.Vector3, bool> Ball(UnityEngine.Vector3 tracked, UnityEngine.Vector3 min, UnityEngine.Vector3 max) => s =>
            {
                UnityEngine.Vector3 c = tracked + s;
                float dx = Math.Max(min.x - c.x, Math.Max(0f, c.x - max.x));
                float dy = Math.Max(min.y - c.y, Math.Max(0f, c.y - max.y));
                float dz = Math.Max(min.z - c.z, Math.Max(0f, c.z - max.z));
                return dx * dx + dy * dy + dz * dz < R * R;
            };
            UnityEngine.Vector3? Run(Func<UnityEngine.Vector3, bool> blocked, UnityEngine.Vector3 from)
                => (UnityEngine.Vector3?)shift.Invoke(null, new object[] { blocked, from, UnityEngine.Vector3.zero, axes, 0.005f, 0.15f, 0.03f });
            var slabMin = new UnityEngine.Vector3(0.05f, -0.05f, -0.3f);
            var slabMax = new UnityEngine.Vector3(0.09f, 0.05f, 0.3f); // a 4 cm receiver

            // A swipe from 2 cm before the receiver to 6 cm past it in one frame: the tracked hand lands clear on the far side.
            var far = new UnityEngine.Vector3(0.15f, 0f, 0f);
            Func<UnityEngine.Vector3, bool> slab = Ball(far, slabMin, slabMax);
            UnityEngine.Vector3? r = Run(slab, new UnityEngine.Vector3(-0.02f, 0f, 0f) - far);
            UnityEngine.Vector3 glove = far + r.GetValueOrDefault();
            Check(r.HasValue && !slab(r.Value) && glove.x < slabMin.x - R + 0.006f,
                  $"Glove sweep: a fast swipe through a 4 cm receiver stays on the near side (glove x {glove.x * 100f:0.0} cm, wall at {(slabMin.x - R) * 100f:0.0})");

            // The same swipe on 30 cm past it: the real hand is far beyond the gun, the glove is let go to it.
            var wayPast = new UnityEngine.Vector3(0.30f, 0f, 0f);
            r = Run(Ball(wayPast, slabMin, slabMax), new UnityEngine.Vector3(-0.02f, 0f, 0f) - wayPast);
            Check(r.HasValue && r.Value.sqrMagnitude < 1e-8f, "Glove sweep: a hand 30 cm past the gun takes the glove with it (released)");

            // Pushed 10 cm deep into a 20 cm block: the glove stays at the surface, never inside.
            var blockMax = new UnityEngine.Vector3(0.25f, 0.05f, 0.3f);
            var deep = new UnityEngine.Vector3(0.15f, 0f, 0f);
            Func<UnityEngine.Vector3, bool> block = Ball(deep, slabMin, blockMax);
            r = Run(block, new UnityEngine.Vector3(-0.02f, 0f, 0f) - deep);
            glove = deep + r.GetValueOrDefault();
            Check(r.HasValue && !block(r.Value) && Math.Abs(glove.x - (slabMin.x - R)) < 0.006f,
                  $"Glove sweep: a hand pushed 10 cm into the gun keeps the glove at its surface (glove x {glove.x * 100f:0.0} cm)");

            // Nothing in the way: the glove is drawn exactly at the hand.
            r = Run(Ball(new UnityEngine.Vector3(-0.2f, 0f, 0f), slabMin, slabMax), new UnityEngine.Vector3(-0.05f, 0f, 0f));
            Check(r.HasValue && r.Value.sqrMagnitude < 1e-8f, "Glove sweep: a hand clear of the gun is followed exactly");

            // Pushed diagonally into a wall: the glove stops at it and slides up to the hand's height.
            var wallMax = new UnityEngine.Vector3(0.5f, 1f, 1f);
            var wallMin = new UnityEngine.Vector3(0.05f, -1f, -1f);
            var diag = new UnityEngine.Vector3(0.1f, 0.1f, 0f);
            Func<UnityEngine.Vector3, bool> wall = Ball(diag, wallMin, wallMax);
            r = Run(wall, new UnityEngine.Vector3(0.01f, 0f, 0f) - diag);
            glove = diag + r.GetValueOrDefault();
            Check(r.HasValue && !wall(r.Value) && Math.Abs(glove.y - 0.1f) < 0.006f && glove.x < wallMin.x - R + 0.006f,
                  $"Glove sweep: pushed diagonally into a wall the glove slides along it to the hand's height (glove {glove.x * 100f:0.0}, {glove.y * 100f:0.0} cm)");

            // Fingers closed 5 mm into the receiver: freed on their own side, not pushed through.
            var inside = new UnityEngine.Vector3(0.1f, 0f, 0f);
            Func<UnityEngine.Vector3, bool> grip = Ball(inside, slabMin, blockMax);
            r = Run(grip, new UnityEngine.Vector3(0.025f, 0f, 0f) - inside);
            glove = inside + r.GetValueOrDefault();
            Check(r.HasValue && !grip(r.Value) && glove.x < slabMin.x - R + 0.006f,
                  $"Glove sweep: fingers a few millimetres in are freed on their own side (glove x {glove.x * 100f:0.0} cm)");

            // Its last place deep in the gun (the gun swung onto the hand): no contact to keep; the caller searches instead.
            r = Run(grip, new UnityEngine.Vector3(0.15f, 0f, 0f) - inside);
            Check(!r.HasValue, "Glove sweep: a last place deep in the gun is left to the caller's search");
        }

        /// <summary>
        /// The physics pieces fitted to a model's points (ShapeFit.FitCloud: what a gun and a magazine collide and are touched
        /// with). A gun-like cloud (a receiver, a round barrel ahead of it, a raked grip under it) is covered: every point lies
        /// inside some piece (its hull tested along 98 directions, 3 mm of play), in at most 16 pieces. A flat cloud (a sight's
        /// glass), points on a line and one point repeated give no throw and no NaN.
        /// </summary>
        private static void ShapeFitTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo fit = mod.GetType("RavenfieldVR.Weapons.ShapeFit")?.GetMethod("FitCloud");
            Check(fit != null, "Shape fit: ShapeFit.FitCloud found");
            if (fit == null)
            {
                return;
            }
            List<UnityEngine.Vector3[]> Fit(List<UnityEngine.Vector3> cloud)
            {
                var pieces = (Array)fit.Invoke(null, new object[] { cloud, 0.03f, 16 });
                var hulls = new List<UnityEngine.Vector3[]>();
                foreach (object piece in pieces)
                {
                    hulls.Add((UnityEngine.Vector3[])piece.GetType().GetField("Points").GetValue(piece));
                }
                return hulls;
            }
            var rng = new Random(7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var gun = new List<UnityEngine.Vector3>();
            for (int i = 0; i < 1200; i++)
            {
                // The receiver's surface: 30 x 5 x 8 cm.
                float x = R(-0.025f, 0.025f), y = R(-0.04f, 0.04f), z = R(-0.15f, 0.15f);
                int face = rng.Next(3);
                if (face == 0) x = rng.Next(2) == 0 ? -0.025f : 0.025f;
                else if (face == 1) y = rng.Next(2) == 0 ? -0.04f : 0.04f;
                else z = rng.Next(2) == 0 ? -0.15f : 0.15f;
                gun.Add(new UnityEngine.Vector3(x, y, z));
            }
            for (int i = 0; i < 900; i++)
            {
                // The barrel: 1.2 cm round, 40 cm ahead of the receiver.
                double t = rng.NextDouble() * Math.PI * 2;
                gun.Add(new UnityEngine.Vector3(0.012f * (float)Math.Cos(t), 0.02f + 0.012f * (float)Math.Sin(t), R(0.15f, 0.55f)));
            }
            for (int i = 0; i < 500; i++)
            {
                // The grip: 3 x 3 x 11 cm under the receiver, raked back 20 degrees.
                float d = R(0f, 0.11f), u = R(-0.015f, 0.015f), v = R(-0.015f, 0.015f);
                gun.Add(new UnityEngine.Vector3(u, -0.04f - d * 0.94f, -0.08f - d * 0.34f + v));
            }
            List<UnityEngine.Vector3[]> pieces0 = Fit(gun);
            var timing = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 20; k++)
            {
                Fit(gun);
            }
            Console.WriteLine($"TIMING shape fit: {timing.Elapsed.TotalMilliseconds / 20:0.00} ms a fit of {gun.Count} points; hull points {pieces0.Sum(h => h.Length)}");
            // A thin part (a 1 mm strip 60 cm long, 3 cm wide): made solid it is doubled out along its thin axis, and a hull past
            // 255 points does not cook (it became a box).
            var plate = new List<UnityEngine.Vector3>();
            for (int i = 0; i < 4000; i++)
            {
                plate.Add(new UnityEngine.Vector3(R(-0.015f, 0.015f), R(-0.0005f, 0.0005f), R(-0.3f, 0.3f)));
            }
            List<UnityEngine.Vector3[]> plateHulls = Fit(plate);
            Check(plateHulls.Count > 0 && plateHulls.All(h => h.Length <= 255),
                  $"Shape fit: a thin plate's pieces stay at or under 255 hull points ({string.Join("/", plateHulls.Select(h => h.Length))})");
            var dirs = new List<UnityEngine.Vector3>();
            for (int i = 0; i < 98; i++)
            {
                // A Fibonacci sphere.
                double zz = 1 - 2 * (i + 0.5) / 98, rr = Math.Sqrt(1 - zz * zz), ph = i * Math.PI * (3 - Math.Sqrt(5));
                dirs.Add(new UnityEngine.Vector3((float)(rr * Math.Cos(ph)), (float)(rr * Math.Sin(ph)), (float)zz));
            }
            // How far a point is outside a piece's hull (0 inside), along the worst of the directions.
            float Outside(UnityEngine.Vector3 p0, UnityEngine.Vector3[] hull)
            {
                float worst = 0f;
                foreach (UnityEngine.Vector3 d in dirs)
                {
                    float most = float.MinValue;
                    foreach (UnityEngine.Vector3 q in hull)
                    {
                        most = Math.Max(most, d.x * q.x + d.y * q.y + d.z * q.z);
                    }
                    worst = Math.Max(worst, d.x * p0.x + d.y * p0.y + d.z * p0.z - most);
                }
                return worst;
            }
            var parts = new[] { "receiver", "barrel", "grip" };
            var missed = new int[3];
            var far = new float[3];
            for (int i = 0; i < gun.Count; i++)
            {
                float best = float.MaxValue;
                foreach (UnityEngine.Vector3[] h in pieces0)
                {
                    best = Math.Min(best, Outside(gun[i], h));
                }
                int part = i < 1200 ? 0 : i < 2100 ? 1 : 2;
                if (best > 0.003f)
                {
                    missed[part]++;
                    far[part] = Math.Max(far[part], best);
                }
            }
            int uncovered = missed[0] + missed[1] + missed[2];
            string where = string.Join(", ", new[] { 0, 1, 2 }.Where(k => missed[k] > 0).Select(k => $"{parts[k]} {missed[k]} (up to {far[k] * 1000f:0} mm)").ToArray());
            Check(pieces0.Count >= 1 && pieces0.Count <= 16 && uncovered == 0,
                $"Shape fit: a gun-like cloud of {gun.Count} points in {pieces0.Count} piece(s), {uncovered} point(s) outside every piece{(uncovered > 0 ? ": " + where : "")}");
            bool Clean(List<UnityEngine.Vector3> cloud, out string what)
            {
                try
                {
                    foreach (UnityEngine.Vector3[] hull in Fit(cloud))
                    {
                        foreach (UnityEngine.Vector3 q in hull)
                        {
                            if (float.IsNaN(q.x + q.y + q.z) || float.IsInfinity(q.x + q.y + q.z))
                            {
                                what = "a NaN or infinite point";
                                return false;
                            }
                        }
                    }
                    what = "clean";
                    return true;
                }
                catch (System.Reflection.TargetInvocationException e)
                {
                    what = e.InnerException?.GetType().Name + ": " + e.InnerException?.Message;
                    return false;
                }
            }
            var flat = new List<UnityEngine.Vector3>();
            var line = new List<UnityEngine.Vector3>();
            var same = new List<UnityEngine.Vector3>();
            for (int i = 0; i < 200; i++)
            {
                flat.Add(new UnityEngine.Vector3(R(-0.02f, 0.02f), R(-0.015f, 0.015f), 0f));
                line.Add(new UnityEngine.Vector3(0f, 0f, R(0f, 0.3f)));
                same.Add(new UnityEngine.Vector3(0.01f, 0.02f, 0.03f));
            }
            Check(Clean(flat, out string flatWhat), "Shape fit: a flat cloud (a sight's glass): " + flatWhat);
            Check(Clean(line, out string lineWhat), "Shape fit: points on a line: " + lineWhat);
            Check(Clean(same, out string sameWhat), "Shape fit: one point repeated: " + sameWhat);
        }

        /// <summary>
        /// A Unity pose as OpenVR's matrix (the loading screen's overlay is placed with it): the inverse of OpenVRMath.ToUnity,
        /// the Z axis mirrored. Identity and a position, a quarter turn to the right (Unity's forward onto +x: OpenVR's forward,
        /// its -z column, onto +x too), and a rotation part that stays a rotation (orthonormal, not mirrored).
        /// </summary>
        private static void PoseToOpenVrTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo from = mod.GetType("RavenfieldVR.Runtime.OpenVRMath")?.GetMethod("FromUnity");
            Check(from != null, "Pose to OpenVR: OpenVRMath.FromUnity found");
            if (from == null)
            {
                return;
            }
            float[] M(UnityEngine.Vector3 p, UnityEngine.Quaternion q)
            {
                object r = from.Invoke(null, new object[] { p, q });
                var f = new float[12];
                for (int k = 0; k < 12; k++)
                {
                    f[k] = (float)r.GetType().GetField("m" + k).GetValue(r);
                }
                return f;
            }
            bool Near(float a, float b) => Math.Abs(a - b) < 1e-5f;
            float[] m = M(new UnityEngine.Vector3(1f, 2f, 3f), UnityEngine.Quaternion.identity);
            Check(Near(m[0], 1f) && Near(m[5], 1f) && Near(m[10], 1f) && Near(m[1], 0f) && Near(m[2], 0f) && Near(m[6], 0f)
                  && Near(m[3], 1f) && Near(m[7], 2f) && Near(m[11], -3f), "Pose to OpenVR: identity at (1, 2, 3) is identity at (1, 2, -3)");
            float h = (float)Math.Sqrt(0.5);
            m = M(UnityEngine.Vector3.zero, new UnityEngine.Quaternion(0f, h, 0f, h)); // 90 degrees about up
            Check(Near(-m[2], 1f) && Near(-m[6], 0f) && Near(-m[10], 0f) && Near(m[0], 0f) && Near(m[8], 1f),
                "Pose to OpenVR: a quarter turn to the right looks along +x (forward column " + (-m[2]) + ", " + (-m[6]) + ", " + (-m[10]) + ")");
            var q = new UnityEngine.Quaternion(0.1f, 0.7f, -0.3f, 0.64f);
            float n = (float)Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            m = M(UnityEngine.Vector3.zero, new UnityEngine.Quaternion(q.x / n, q.y / n, q.z / n, q.w / n));
            float[] c0 = { m[0], m[4], m[8] }, c1 = { m[1], m[5], m[9] }, c2 = { m[2], m[6], m[10] };
            float Dot(float[] a, float[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
            float det = c0[0] * (c1[1] * c2[2] - c1[2] * c2[1]) - c1[0] * (c0[1] * c2[2] - c0[2] * c2[1]) + c2[0] * (c0[1] * c1[2] - c0[2] * c1[1]);
            Check(Near(Dot(c0, c0), 1f) && Near(Dot(c1, c1), 1f) && Near(Dot(c2, c2), 1f) && Near(Dot(c0, c1), 0f) && Near(Dot(c1, c2), 0f)
                  && Near(det, 1f), $"Pose to OpenVR: any turn stays a rotation (det {det:0.000})");
        }

        /// <summary>
        /// What counts as a shell (the shotgun's own shell copied into the hand, its loading port and chambers found from it): the
        /// reload shells of the exported shotguns (rig.json's magBoundsSize, 2026-10-19), and not a rifle magazine, a pistol
        /// magazine, an RPG's rocket or a pistol round.
        /// </summary>
        private static void ShellSizeTests(System.Reflection.Assembly mod)
        {
            var shellSized = mod.GetType("RavenfieldVR.Weapons.WeaponAnalyzer")?.GetMethod("ShellSized", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(shellSized != null, "Shell sizes: WeaponAnalyzer.ShellSized found");
            if (shellSized == null)
            {
                return;
            }
            bool Shell(float x, float y, float z) => (bool)shellSized.Invoke(null, new object[] { new UnityEngine.Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(x, y, z)) });
            var wrong = new List<string>();
            var shells = new Dictionary<string, UnityEngine.Vector3>
            {
                { "R870", new UnityEngine.Vector3(0.022f, 0.058f, 0.022f) }, { "M500", new UnityEngine.Vector3(0.022f, 0.059f, 0.022f) },
                { "76 EAGLE", new UnityEngine.Vector3(0.023f, 0.064f, 0.027f) }, { "M1014", new UnityEngine.Vector3(0.021f, 0.070f, 0.021f) },
                { "DOUBLE-BARREL", new UnityEngine.Vector3(0.032f, 0.071f, 0.032f) }, { "M1878", new UnityEngine.Vector3(0.035f, 0.108f, 0.035f) },
                { "mw-m870", new UnityEngine.Vector3(0.023f, 0.061f, 0.023f) },
            };
            foreach (KeyValuePair<string, UnityEngine.Vector3> kv in shells)
            {
                if (!Shell(kv.Value.x, kv.Value.y, kv.Value.z))
                {
                    wrong.Add(kv.Key + "'s shell (not taken)");
                }
            }
            var not = new Dictionary<string, UnityEngine.Vector3>
            {
                { "an HK416 magazine", new UnityEngine.Vector3(0.03f, 0.09f, 0.20f) }, { "a P220 magazine", new UnityEngine.Vector3(0.02f, 0.07f, 0.12f) },
                { "an RPG-7 rocket", new UnityEngine.Vector3(0.07f, 0.79f, 0.07f) }, { "a 9 mm round", new UnityEngine.Vector3(0.01f, 0.02f, 0.01f) },
                { "a drum", new UnityEngine.Vector3(0.09f, 0.10f, 0.09f) }, { "a 7.62x51 round", new UnityEngine.Vector3(0.012f, 0.071f, 0.012f) },
                { "a .357 round", new UnityEngine.Vector3(0.010f, 0.040f, 0.010f) },
            };
            foreach (KeyValuePair<string, UnityEngine.Vector3> kv in not)
            {
                if (Shell(kv.Value.x, kv.Value.y, kv.Value.z))
                {
                    wrong.Add(kv.Key + " (taken for a shell)");
                }
            }
            Check(wrong.Count == 0, "Shell sizes: the shotguns' own shells are shells, magazines, rockets and pistol rounds are not" + (wrong.Count > 0 ? ": " + string.Join(", ", wrong.ToArray()) : ""));
        }

        /// <summary>A held thing's blow names: one per PropKind in its order, then the grenade, then the fist (indexed by the kind's number).</summary>
        private static void BlowLabelTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            Type melee = mod.GetType("RavenfieldVR.Weapons.MeleeHandler");
            var labels = melee?.GetField("BlowLabels", flags)?.GetValue(null) as string[];
            var keys = melee?.GetField("BlowKeys", flags)?.GetValue(null) as string[];
            Type kind = mod.GetType("RavenfieldVR.Weapons.PropKind");
            Check(labels != null && keys != null && kind != null, "Blow labels: MeleeHandler.BlowLabels, BlowKeys and PropKind found");
            if (labels == null || keys == null || kind == null)
            {
                return;
            }
            var names = new List<string>();
            foreach (object k in Enum.GetValues(kind))
            {
                names.Add(k.ToString().ToLowerInvariant());
                Check((int)k == names.Count - 1, $"Blow labels: PropKind.{k} numbered by its place");
            }
            names.Add("grenade");
            bool match = labels.Length == names.Count + 1 && keys.Length == names.Count + 1;
            for (int i = 0; match && i < names.Count; i++)
            {
                match = labels[i] == "a held " + names[i] && keys[i] == "blow:" + names[i];
            }
            match &= labels[labels.Length - 1] == "a fist" && keys[keys.Length - 1] == "blow:fist";
            Check(match, "Blow labels: one label and key per PropKind in its order, then the grenade, then the fist");
        }

        /// <summary>
        /// A held or thrown soldier's impacts (BodyImpacts, after Boneworks' blunt impact damage): nothing below the threshold, then
        /// more the faster, never past the cap.
        /// </summary>
        private static void BodyImpactTests(System.Reflection.Assembly mod)
        {
            Type impacts = mod.GetType("RavenfieldVR.Weapons.BodyImpacts");
            System.Reflection.MethodInfo damage = impacts?.GetMethod("ImpactDamage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(damage != null, "Body impacts: BodyImpacts.ImpactDamage found");
            if (damage == null)
            {
                return;
            }
            float D(float speed) => (float)damage.Invoke(null, new object[] { speed });
            Check(D(0f) == 0f && D(3f) == 0f && D(4f) > 0f, "Body impacts: a body dropped or dragged (3 m/s or less) is not hurt, a slam at 4 is");
            Check(D(6f) > 0f && D(6f) < D(9f), "Body impacts: past the threshold, harder hurts more");
            Check(D(9f) - D(8f) > D(7f) - D(6f), "Body impacts: by the speed squared (Boneworks' impact energy), each m/s more hurts more");
            Check(D(20f) == D(60f) && D(60f) < 50f, $"Body impacts: one impact is capped below half a soldier's health ({D(60f):0})");
        }

        /// <summary>
        /// The fast test mode's mod filter (-rfvr-mods=): tokens parsed, a mod kept by its workshop id or a word of its title,
        /// "none" keeping no mod, no option keeping every mod.
        /// </summary>
        private static void TestHostTests(System.Reflection.Assembly mod)
        {
            Type host = mod.GetType("RavenfieldVR.Core.TestHost");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo parse = host?.GetMethod("ParseMods", flags);
            System.Reflection.MethodInfo keeps = host?.GetMethod("Keeps", flags, null, new[] { typeof(string[]), typeof(string), typeof(string), typeof(string) }, null);
            Check(parse != null && keeps != null, "Fast test mode: ParseMods and Keeps found");
            if (parse == null || keeps == null)
            {
                return;
            }
            var tokens = (string[])parse.Invoke(null, new object[] { new[] { "ravenfield.exe", "-vr", "-rfvr-mods= 2900000001 , Shotguns ,," } });
            Check(tokens != null && string.Join("|", tokens) == "2900000001|shotguns", $"Fast test mode: tokens parsed ({(tokens == null ? "null" : string.Join("|", tokens))})");
            Check(parse.Invoke(null, new object[] { new[] { "ravenfield.exe", "-vr" } }) == null, "Fast test mode: no option, no filter");
            bool K(string[] t, string id, string folder, string title) => (bool)keeps.Invoke(null, new object[] { t, id, folder, title });
            Check(K(tokens, "2900000001", "2900000001", "Modern Rifles Pack") && K(tokens, "2900000002", "2900000002", "Shotguns Expansion")
                  && !K(tokens, "2900000003", "2900000003", "Vehicles Pack"), "Fast test mode: a mod kept by its workshop id or a word of its title, others not");
            Check(!K(new[] { "none" }, "2900000001", "2900000001", "Modern Rifles Pack") && K(null, "1", "1", "Any"),
                  "Fast test mode: none keeps no mod, no filter keeps every mod");
            Check(!K(new[] { "ar" }, "2900000001", "2900000001", "Modern Rifles Pack") && K(new[] { "rifles pack" }, "2900000001", "2900000001", "Modern Rifles Pack")
                  && K(new[] { "m4" }, "2900000004", "2900000004", "[M4] Carbine (Mk2)") && !K(new[] { "rifles modern" }, "2900000001", "2900000001", "Modern Rifles Pack"),
                  "Fast test mode: whole words of the title only, several words in a row");
        }

        /// <summary>
        /// The frame-rate log's percentiles from its 0.25 ms buckets: the upper edge of the bucket the share falls in.
        /// </summary>
        private static void FrameBudgetTests(System.Reflection.Assembly mod)
        {
            Type budget = mod.GetType("RavenfieldVR.Core.FrameBudget");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var buckets = budget?.GetField("Buckets", flags)?.GetValue(null) as int[];
            System.Reflection.FieldInfo frames = budget?.GetField("_frames", flags);
            System.Reflection.MethodInfo percentile = budget?.GetMethod("Percentile", flags);
            Check(buckets != null && frames != null && percentile != null, "Frame budget: buckets, count and percentile found");
            if (buckets == null || frames == null || percentile == null)
            {
                return;
            }
            Array.Clear(buckets, 0, buckets.Length);
            buckets[40] = 50; // 10.00-10.25 ms
            buckets[44] = 45; // 11.00-11.25 ms
            buckets[100] = 5; // 25.00-25.25 ms
            frames.SetValue(null, 100);
            // (The buckets and count are passed in: the GPU times have a set of their own.)
            float P(float share) => (float)percentile.Invoke(null, new object[] { buckets, 100, share });
            string got = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.00} {1:0.00} {2:0.00}", P(0.5f), P(0.95f), P(0.99f));
            Check(got == "10.25 11.25 25.25", $"Frame budget: median, 95th and 99th from the buckets ({got})");
            Array.Clear(buckets, 0, buckets.Length);
            frames.SetValue(null, 0);
        }

        /// <summary>
        /// The names a script's key polls are matched by (Input.GetKey(string)'s): letters, digits, function keys, keypad, mouse,
        /// named keys, and a code past the cached range still named.
        /// </summary>
        private static void KeyNameTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo name = null;
            Type keys = mod.GetType("RavenfieldVR.Input.ScriptKeys");
            foreach (System.Reflection.MethodInfo m in keys != null ? keys.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static) : new System.Reflection.MethodInfo[0])
            {
                if (m.Name == "Name" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsEnum)
                {
                    name = m;
                }
            }
            Check(name != null, "Key names: ScriptKeys.Name(KeyCode) found");
            if (name == null)
            {
                return;
            }
            Type keyCode = name.GetParameters()[0].ParameterType;
            string N(int code) => (string)name.Invoke(null, new[] { Enum.ToObject(keyCode, code) });
            // KeyCode: A 97, Alpha3 51, F5 286, Keypad7 263, Mouse1 324, LeftShift 304.
            string got = $"{N(97)}|{N(51)}|{N(286)}|{N(263)}|{N(324)}|{N(304)}|{N(97)}";
            Check(got == "a|3|f5|[7]|mouse 1|left shift|a", $"Key names: as Input.GetKey(string) names them, cached or not ({got})");
            Check(!string.IsNullOrEmpty(N(700)), "Key names: a code past the cache still gets a name");
        }

        /// <summary>
        /// The grenade hand's and the dud copy's arm-bone test: an arm's bones are arms, a gun's or grenade's handles, handguards
        /// and arming levers are not (the names from the exported weapons; a stick grenade's "Handle" bone lost its mesh).
        /// </summary>
        private static void ArmNameTests(System.Reflection.Assembly mod)
        {
            var arm = mod.GetType("RavenfieldVR.Weapons.ThrowableHandler")?.GetField("ArmName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                ?.GetValue(null) as System.Text.RegularExpressions.Regex;
            Check(arm != null, "Arm names: ThrowableHandler.ArmName found");
            if (arm == null)
            {
                return;
            }
            var wrong = new List<string>();
            foreach (string name in new[] { "Hand.R", "hand_l", "LeftHand", "RightForeArm", "UpperArm_L", "arm_R", "Arm", "Finger_01", "Thumb.L", "Wrist", "Palm", "Elbow", "Shoulder.R", "Clavicle" })
            {
                if (!arm.IsMatch(name))
                {
                    wrong.Add(name + " (an arm, not taken)");
                }
            }
            foreach (string name in new[] { "Charging Handle", "HandGuard", "handguard_ar15_kac_ris_LOD0_0", "Bolt Handle", "Handle", "QJB201_CatchHandle", "Handrail",
                                            "Arming_Lever", "Armed", "Armour", "Armor", "Armature", "Spoon", "Pin", "Grenade_Body" })
            {
                if (arm.IsMatch(name))
                {
                    wrong.Add(name + " (not an arm, taken)");
                }
            }
            Check(wrong.Count == 0, "Arm names: arm bones taken, handles, handguards and arming levers not" + (wrong.Count > 0 ? ": " + string.Join(", ", wrong) : ""));
        }

        /// <summary>
        /// The graphics presets: each one at least the one below it (resolution, shadows, detail, view distance; a finer terrain
        /// error), and the launcher's own copy of their render scales the same as the mod's (picking a preset in the launcher and
        /// in the headset must give the same resolution).
        /// </summary>
        private static void PresetTests(System.Reflection.Assembly mod)
        {
            Type presets = mod.GetType("RavenfieldVR.Core.GraphicsPresets"), presetEnum = mod.GetType("RavenfieldVR.Core.GraphicsPreset");
            var profiles = presets?.GetField("Profiles", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as System.Collections.IDictionary;
            Check(profiles != null && presetEnum != null, "Presets: GraphicsPresets.Profiles found");
            if (profiles == null || presetEnum == null)
            {
                return;
            }
            string[] order = { "Low", "Medium", "High", "Ultra" };
            float Field(string preset, string field)
            {
                object p = profiles[Enum.Parse(presetEnum, preset)];
                object v = p.GetType().GetField(field).GetValue(p);
                return Convert.ToSingle(v is Enum ? (object)(int)v : v);
            }
            var wrong = new List<string>();
            string[] rising = { "RenderScale", "Msaa", "ShadowDistance", "Cascades", "ShadowResolution", "LodBias", "PixelLights", "DetailDensity", "DetailDistance", "TreeDistance", "FarClip" };
            for (int i = 1; i < order.Length; i++)
            {
                foreach (string f in rising)
                {
                    if (Field(order[i], f) < Field(order[i - 1], f))
                    {
                        wrong.Add($"{order[i]}.{f} {Field(order[i], f)} under {order[i - 1]}'s {Field(order[i - 1], f)}");
                    }
                }
                if (Field(order[i], "MinPixelError") > Field(order[i - 1], "MinPixelError") || Field(order[i], "TextureLimit") > Field(order[i - 1], "TextureLimit"))
                {
                    wrong.Add($"{order[i]}'s terrain error or texture limit coarser than {order[i - 1]}'s");
                }
            }
            Check(wrong.Count == 0, "Presets: each one at least the one below it" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""));
            var launcher = typeof(RavenfieldVR.Launcher.PluginConfig).GetField("PresetRenderScale", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                ?.GetValue(null) as Dictionary<string, string>;
            var differ = new List<string>();
            foreach (string preset in order)
            {
                string scale = launcher != null && launcher.TryGetValue(preset, out string s) ? s : "none";
                if (scale == "none" || Math.Abs(float.Parse(scale, System.Globalization.CultureInfo.InvariantCulture) - Field(preset, "RenderScale")) > 1e-4f)
                {
                    differ.Add($"{preset}: launcher {scale}, mod {Field(preset, "RenderScale")}");
                }
            }
            Check(launcher != null && differ.Count == 0, "Presets: the launcher's render scale for each preset is the mod's" + (differ.Count > 0 ? ": " + string.Join("; ", differ) : ""));
        }

        /// <summary>
        /// The runtime self-repair (plugins-only installs): with nothing to copy from it says what is missing instead of asking
        /// for a restart that would change nothing; with the release's copies it puts them in place; once there it is quiet.
        /// </summary>
        private static void InstallCheckTests(System.Reflection.Assembly mod)
        {
            Type check = mod.GetType("RavenfieldVR.Core.InstallCheck"), plugin = mod.GetType("RavenfieldVR.Core.VRPlugin");
            System.Reflection.MethodInfo run = check?.GetMethod("Run");
            System.Reflection.PropertyInfo dir = plugin?.GetProperty("PluginDir");
            Check(run != null && dir != null, "Install check: InstallCheck.Run and VRPlugin.PluginDir found");
            if (run == null || dir == null)
            {
                return;
            }
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-installcheck-" + Guid.NewGuid().ToString("N"));
            string game = System.IO.Path.Combine(root, "game"), pluginDir = System.IO.Path.Combine(root, "plugin");
            string runtime = System.IO.Path.Combine(pluginDir, "runtime");
            object before = dir.GetValue(null);
            try
            {
                System.IO.Directory.CreateDirectory(game);
                System.IO.Directory.CreateDirectory(runtime);
                dir.SetValue(null, pluginDir);
                string empty = (string)run.Invoke(null, new object[] { game });
                Check(empty != null && empty.Contains("is missing") && !empty.Contains("restart"),
                    $"Install check: an empty runtime folder says what is missing, not restart ({empty})");
                // The release's copies, from the last packaged build when there is one.
                string shipped = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(mod.Location), "..", "dist", "RavenfieldVR", "BepInEx", "plugins", "RavenfieldVR", "runtime");
                if (System.IO.Directory.Exists(shipped))
                {
                    foreach (string f in new[] { "XRSDKOpenVR.dll.bin", "openvr_api.dll.bin", "UnitySubsystemsManifest.json" })
                    {
                        System.IO.File.Copy(System.IO.Path.Combine(shipped, f), System.IO.Path.Combine(runtime, f), true);
                    }
                    string installed = (string)run.Invoke(null, new object[] { game });
                    string again = (string)run.Invoke(null, new object[] { game });
                    Check(installed != null && installed.StartsWith("Installed") && again == null,
                        $"Install check: the release's copies are put in place, then nothing to do ({installed} / {again ?? "null"})");
                }
            }
            finally
            {
                dir.SetValue(null, before);
                try
                {
                    System.IO.Directory.Delete(root, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        /// <summary>
        /// A dashboard handler that throws is logged, not thrown out of the event pump (which skipped the mod's whole frame), and
        /// the dashboard state still follows SteamVR.
        /// </summary>
        private static void EventGuardTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            Type rt = mod.GetType("RavenfieldVR.Runtime.OpenVRRuntime"), log = mod.GetType("RavenfieldVR.Core.Log");
            System.Reflection.MethodInfo set = rt?.GetMethod("SetDashboard", any);
            System.Reflection.EventInfo changed = rt?.GetEvent("DashboardChanged"), logged = log?.GetEvent("ExceptionLogged");
            Check(set != null && changed != null && logged != null, "Event guard: OpenVRRuntime.SetDashboard and its event found");
            if (set == null || changed == null || logged == null)
            {
                return;
            }
            int logs = 0;
            Action<bool> thrower = open => throw new InvalidOperationException("handler");
            Action<string, Exception> counter = (context, e) => logs++;
            changed.AddEventHandler(null, thrower);
            logged.AddEventHandler(null, counter);
            bool threw = false;
            try
            {
                set.Invoke(null, new object[] { true });
            }
            catch (System.Reflection.TargetInvocationException)
            {
                threw = true;
            }
            bool open = (bool)rt.GetProperty("DashboardOpen").GetValue(null);
            changed.RemoveEventHandler(null, thrower);
            set.Invoke(null, new object[] { false });
            logged.RemoveEventHandler(null, counter);
            Check(!threw && logs == 1 && open, $"Event guard: a throwing dashboard handler is logged, not thrown (threw {threw}, logged {logs}, open {open})");
        }

        /// <summary>
        /// SteamVR's right-handed space into Unity's left-handed one: positions flip z, angular velocities (axial vectors) flip
        /// x and y. They must agree with each other: a point p of a hand spinning at w moves at w x p, and after the conversion the
        /// same must hold with Unity's cross product. Wrong, a thrown magazine or grenade spins the wrong way.
        /// </summary>
        private static void HandednessTests(System.Reflection.Assembly mod)
        {
            Type math = mod.GetType("RavenfieldVR.Runtime.OpenVRMath"), vec = mod.GetType("Valve.VR.HmdVector3_t");
            System.Reflection.MethodInfo toVec = math?.GetMethod("ToUnityVector"), toAng = math?.GetMethod("ToUnityAngular");
            Check(toVec != null && toAng != null && vec != null, "Handedness: OpenVRMath's vector conversions found");
            if (toVec == null || toAng == null || vec == null)
            {
                return;
            }
            object V(float a, float b, float c)
            {
                object v = Activator.CreateInstance(vec);
                vec.GetField("v0").SetValue(v, a);
                vec.GetField("v1").SetValue(v, b);
                vec.GetField("v2").SetValue(v, c);
                return v;
            }
            UnityEngine.Vector3 Conv(System.Reflection.MethodInfo m, object v) => (UnityEngine.Vector3)m.Invoke(null, new[] { v });
            var p0 = Conv(toVec, V(1f, 2f, 3f));
            Check(p0 == new UnityEngine.Vector3(1f, 2f, -3f), $"Handedness: a position flips z ({p0})");
            var rng = new Random(11);
            float R() => (float)(rng.NextDouble() * 4 - 2);
            double worst = 0;
            for (int n = 0; n < 1000; n++)
            {
                float wx = R(), wy = R(), wz = R(), px = R(), py = R(), pz = R();
                // w x p in SteamVR's space (the same component formula as Unity's Cross).
                float vx = wy * pz - wz * py, vy = wz * px - wx * pz, vz = wx * py - wy * px;
                UnityEngine.Vector3 expected = Conv(toVec, V(vx, vy, vz));
                UnityEngine.Vector3 got = UnityEngine.Vector3.Cross(Conv(toAng, V(wx, wy, wz)), Conv(toVec, V(px, py, pz)));
                worst = Math.Max(worst, (expected - got).magnitude);
            }
            Check(worst < 1e-4, $"Handedness: a spinning hand's point moves the same way in both spaces (1000 cases, worst {worst:0.0e0})");
        }

        /// <summary>
        /// The two parsers that guard the game from what a player types: the VR keyboard's field filter (an int too big for an
        /// int threw in the game's int.Parse, task 213) and the config's vectors (a NaN offset hid the hand and the gun).
        /// </summary>
        private static void InputParsingTests(System.Reflection.Assembly mod)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo filter = mod.GetType("RavenfieldVR.UI.VRKeyboard")?.GetMethod("Filter", any),
                parse = mod.GetType("RavenfieldVR.Core.VRConfig")?.GetMethod("TryParseVector", any),
                format = mod.GetType("RavenfieldVR.Core.VRConfig")?.GetMethod("FormatVector", any);
            Check(filter != null && parse != null && format != null, "Parsing: VRKeyboard.Filter and VRConfig's vectors found");
            if (filter == null || parse == null || format == null)
            {
                return;
            }
            string F(string text, bool integer, bool dec, bool alnum, int limit, bool signed = true) =>
                (string)filter.Invoke(null, new object[] { text, integer, dec, alnum, limit, signed });
            var cases = new (string got, string want, string what)[]
            {
                (F(" 42 ", true, false, false, 0), "42", "an int, trimmed"),
                (F("4a2", true, false, false, 0), "42", "an int keeps only digits"),
                (F("--5", true, false, false, 0), "-5", "one leading minus"),
                (F("-5", true, false, false, 0, false), "5", "no minus on a digits-only field"),
                (F("99999999999", true, false, false, 0), null, "an int too big for an int is refused"),
                (F("-", true, false, false, 0), null, "a lone minus is no number"),
                (F("1,5", false, true, false, 0), "1.5", "a decimal comma becomes a point"),
                (F("1.2.3", false, true, false, 0), "1.23", "only the first point counts"),
                (F("-.", false, true, false, 0), null, "a minus and a point are no number"),
                (F("12345", true, false, false, 3), "123", "cut to the field's limit"),
                (F("A b-1", false, false, true, 0), "Ab1", "alphanumeric keeps letters and digits"),
                (F(null, true, false, false, 0), null, "nothing typed"),
            };
            var wrong = new List<string>();
            foreach (var (got, want, what) in cases)
            {
                if (got != want)
                {
                    wrong.Add($"{what}: {(got == null ? "null" : Show(got))}, not {(want == null ? "null" : Show(want))}");
                }
            }
            Check(wrong.Count == 0, $"Keyboard filter: {cases.Length} cases" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""));
            bool P(string text, out UnityEngine.Vector3 v)
            {
                object[] a = { text, null };
                bool ok = (bool)parse.Invoke(null, a);
                v = (UnityEngine.Vector3)a[1];
                return ok;
            }
            bool round = P((string)format.Invoke(null, new object[] { new UnityEngine.Vector3(-0.0125f, 1.5f, 3f) }), out UnityEngine.Vector3 back)
                         && Math.Abs(back.x + 0.013f) < 0.0006f && back.y == 1.5f && back.z == 3f;
            Check(round, "Config vectors: written and read back (to 3 decimals, invariant culture)");
            Check(P("1;2 3", out UnityEngine.Vector3 sep) && sep.z == 3f && !P("1, 2", out _) && !P("NaN, 1, 2", out _) && !P("1e40, 0, 0", out _) && !P("", out _),
                  "Config vectors: ',' ';' or ' ' between them; two numbers, NaN, an overflow or nothing refused");
        }

        /// <summary>
        /// RigidPose's inverse operations (the hands, the keep-out, the guns' frames): a point taken into a pose and out again comes
        /// back, a pose times its inverse is no move. They ran Quaternion.Inverse, a native call, and could not run here at all.
        /// </summary>
        private static void PoseTests(System.Reflection.Assembly mod)
        {
            Type pose = mod.GetType("RavenfieldVR.Runtime.RigidPose");
            Check(pose != null, "Poses: RigidPose found");
            if (pose == null)
            {
                return;
            }
            System.Reflection.MethodInfo into = pose.GetMethod("InverseTransformPoint"), outOf = pose.GetMethod("TransformPoint"),
                inverse = pose.GetMethod("Inverse"), multiply = pose.GetMethod("Multiply"), dirIn = pose.GetMethod("InverseTransformDirection");
            var rng = new Random(3);
            float R() => (float)(rng.NextDouble() * 2 - 1);
            double worstPoint = 0, worstIdentity = 0, worstDir = 0;
            try
            {
                for (int n = 0; n < 2000; n++)
                {
                    var q = new UnityEngine.Quaternion(R(), R(), R(), R());
                    float len = (float)Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
                    q = new UnityEngine.Quaternion(q.x / len, q.y / len, q.z / len, q.w / len);
                    object p = Activator.CreateInstance(pose, new UnityEngine.Vector3(R() * 50f, R() * 50f, R() * 50f), q);
                    var v = new UnityEngine.Vector3(R() * 3f, R() * 3f, R() * 3f);
                    var back = (UnityEngine.Vector3)outOf.Invoke(p, new object[] { into.Invoke(p, new object[] { v }) });
                    worstPoint = Math.Max(worstPoint, (back - v).magnitude);
                    object id = multiply.Invoke(p, new[] { inverse.Invoke(p, null) });
                    var idPos = (UnityEngine.Vector3)pose.GetField("position").GetValue(id);
                    var idRot = (UnityEngine.Quaternion)pose.GetField("rotation").GetValue(id);
                    worstIdentity = Math.Max(worstIdentity, idPos.magnitude + Math.Abs(Math.Abs(idRot.w) - 1));
                    var d = (UnityEngine.Vector3)dirIn.Invoke(p, new object[] { q * v });
                    worstDir = Math.Max(worstDir, (d - v).magnitude);
                }
                Check(worstPoint < 1e-4 && worstDir < 1e-4, $"Poses: a point (and a direction) into a pose and out again comes back ({worstPoint:0.0e0}, {worstDir:0.0e0})");
                Check(worstIdentity < 1e-4, $"Poses: a pose times its inverse is no move ({worstIdentity:0.0e0})");
                System.Reflection.MethodInfo contains = mod.GetType("RavenfieldVR.Runtime.BoundsMath")?.GetMethod("Contains");
                if (contains == null)
                {
                    Check(false, "Bounds: BoundsMath.Contains found");
                    return;
                }
                var box = new UnityEngine.Bounds(new UnityEngine.Vector3(1f, -2f, 0.5f), new UnityEngine.Vector3(0.4f, 1f, 0.2f));
                bool In(float x, float y, float z) => (bool)contains.Invoke(null, new object[] { box, new UnityEngine.Vector3(x, y, z) });
                Check(In(1f, -2f, 0.5f) && In(1.2f, -1.5f, 0.6f) && In(0.8f, -2.5f, 0.4f) && !In(1.2001f, -2f, 0.5f) && !In(1f, -2.5001f, 0.5f)
                      && !In(1f, -2f, 0.3999f), "Bounds: inside and on the faces counts, a hair outside does not (as Unity's)");
            }
            catch (System.Reflection.TargetInvocationException e)
            {
                Check(false, "Poses: threw " + e.InnerException?.Message);
            }
        }

        /// <summary>
        /// The purposes the weapons' own script keys get from their behaviour names, on names from the workshop scan
        /// (tools/export_checks/script_keys_scan.py): what A, the hand and the support trigger do on those guns follows them.
        /// </summary>
        private static void ScriptKeyRuleTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo first = mod.GetType("RavenfieldVR.Input.ScriptKeys")?.GetMethod("FirstRule",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(first != null, "Script keys: FirstRule found");
            if (first == null)
            {
                return;
            }
            string Purpose(string name)
            {
                object rule = first.Invoke(null, new object[] { name });
                return rule == null ? "none" : rule.GetType().GetField("Purpose").GetValue(rule).ToString();
            }
            var expected = new[]
            {
                ("fireMode", "FireMode"), ("FRfiremode", "FireMode"), ("KLVWeaponModeChange", "FireMode"), ("KLVLaser", "Laser"),
                ("KLVFlash", "Light"), ("LaserSight", "Laser"), ("LaserScope", "Magnifier"), ("KLVRereBipod", "Bipod"),
                ("NefWeaponInspect", "Inspect"), ("TacticalSprint", "Sprint"), ("BFV_KillFeed", "Hud"),
                ("MuzzleFlashSuppressor", "Suppressor"), ("FlashHider", "none"), ("ReWeaponSystem", "none"),
            };
            var wrong = new List<string>();
            foreach (var (name, want) in expected)
            {
                string got = Purpose(name);
                if (got != want)
                {
                    wrong.Add($"{name}: {got}, not {want}");
                }
            }
            Check(wrong.Count == 0, $"Script keys: {expected.Length} behaviour names from the workshop take their purpose" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""));
        }

        /// <summary>
        /// The on-screen effects' tone curves and their exp table (LensEffects, computed on a worker thread): a NaN strength
        /// passed both guards and indexed the table at int.MinValue, which threw.
        /// </summary>
        private static void LensToneTests(System.Reflection.Assembly mod)
        {
            Type lens = mod.GetType("RavenfieldVR.Rig.LensEffects");
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo flash = lens?.GetMethod("ToneFlash", any), se = lens?.GetMethod("ToneSe", any), exp = lens?.GetMethod("ExpNeg", any),
                tables = lens?.GetMethod("MakeTables", any);
            Check(flash != null && se != null && exp != null && tables != null, "Lens tones: LensEffects' curves found");
            if (flash == null || se == null || exp == null || tables == null)
            {
                return;
            }
            float Call(System.Reflection.MethodInfo m, float v)
            {
                try
                {
                    return (float)m.Invoke(null, new object[] { v });
                }
                catch (System.Reflection.TargetInvocationException e)
                {
                    Check(false, $"Lens tones: {m.Name}({v}) threw {e.InnerException?.GetType().Name}");
                    return float.NaN;
                }
            }
            Check(Call(flash, float.NaN) == 0f && Call(se, float.NaN) == 0f, "Lens tones: a NaN strength shows nothing");
            tables.Invoke(null, null);
            double worst = 0;
            for (float q = 0f; q < 26f; q += 0.0137f)
            {
                worst = Math.Max(worst, Math.Abs(Call(exp, q) - Math.Exp(-q)));
            }
            Check(worst < 2e-5, $"Lens tones: the exp table within 2e-5 of exp(-q) over 0-26 (worst {worst:0.0e0})");
            Check(Call(flash, 100f) <= 0.94f && Call(flash, 100f) > 0.93f && Call(se, 0.001f) > 0f && Call(se, 0.001f) < 0.01f,
                  "Lens tones: the flash rolls off to 94%, a faint effect stays faint");
        }

        /// <summary>
        /// The mod's JSON reader on what the sandbox (Python's json module) writes: a non-finite number comes out as NaN or
        /// Infinity there, and one such value failed the whole pose file, so every hand pose of that gun was dropped.
        /// </summary>
        private static void JsonTests(System.Reflection.Assembly mod)
        {
            Type json = mod.GetType("RavenfieldVR.Core.MiniJson");
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            System.Reflection.MethodInfo parse = json?.GetMethod("Parse", any), floats = json?.GetMethod("Floats", any), num = json?.GetMethod("Num", any), str = json?.GetMethod("Str", any);
            Check(parse != null && floats != null && num != null && str != null, "JSON: MiniJson found");
            if (parse == null || floats == null || num == null || str == null)
            {
                return;
            }
            object doc = null;
            try
            {
                doc = parse.Invoke(null, new object[] { "{\"hand\": {\"position\": [0.1, -2.5e-1, 3], \"rotation\": [0, 0, NaN, 1], \"curl\": Infinity, \"spread\": -Infinity,"
                                                       + " \"huge\": 1e39, \"far\": [0, 1e39, 0], \"name\": \"M4A1 \\u00e4\\\"x\\\"\"}}" });
            }
            catch (System.Reflection.TargetInvocationException e)
            {
                Check(false, "JSON: Python's NaN / Infinity / -Infinity read (threw " + e.InnerException?.Message + ")");
            }
            if (doc == null)
            {
                return;
            }
            object hand = ((System.Collections.Generic.Dictionary<string, object>)doc)["hand"];
            var pos = (float[])floats.Invoke(null, new object[] { hand, "position", 3 });
            Check(pos != null && Math.Abs(pos[1] + 0.25f) < 1e-6f && pos[2] == 3f, "JSON: numbers with exponents and signs");
            Check(floats.Invoke(null, new object[] { hand, "rotation", 4 }) == null, "JSON: an array with a NaN in it counts as missing (that field only)");
            Check((float)num.Invoke(null, new object[] { hand, "curl", 0.5f }) == 0.5f && (float)num.Invoke(null, new object[] { hand, "spread", 0.25f }) == 0.25f,
                  "JSON: a non-finite number takes the fallback");
            Check((float)num.Invoke(null, new object[] { hand, "huge", 0.5f }) == 0.5f && floats.Invoke(null, new object[] { hand, "far", 3 }) == null,
                  "JSON: a number past a float's range (finite as a double, Infinity as a float) counts as missing");
            Check((string)str.Invoke(null, new object[] { hand, "name" }) == "M4A1 ä\"x\"", "JSON: \\u and quote escapes");
            // Nesting: a deep file is refused with a format error (a stack overflow closes the game, no catch stops it); real
            // nesting still reads.
            bool deepRefused;
            try
            {
                parse.Invoke(null, new object[] { new string('[', 100000) + new string(']', 100000) });
                deepRefused = false;
            }
            catch (System.Reflection.TargetInvocationException e)
            {
                deepRefused = e.InnerException is FormatException;
            }
            object nested = parse.Invoke(null, new object[] { new string('[', 200) + "1" + new string(']', 200) });
            Check(deepRefused && nested != null, "JSON: 100000 levels of nesting refused as a format error, 200 read");
        }

        /// <summary>
        /// Every setting bound into a fresh file: its default is one its own range accepts, and the range is not empty (a default
        /// out of range is clamped silently on the first load, so the documented default was never the one played).
        /// </summary>
        private static void ConfigTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo bind = mod.GetType("RavenfieldVR.Core.VRConfig")?.GetMethod("Bind",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            Check(bind != null, "Settings: VRConfig.Bind found");
            if (bind == null)
            {
                return;
            }
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-config-check-" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                var cfg = new BepInEx.Configuration.ConfigFile(path, true);
                bind.Invoke(null, new object[] { cfg });
                int count = 0, ranged = 0;
                var bad = new List<string>();
                foreach (KeyValuePair<BepInEx.Configuration.ConfigDefinition, BepInEx.Configuration.ConfigEntryBase> kv in cfg)
                {
                    count++;
                    BepInEx.Configuration.ConfigEntryBase entry = kv.Value;
                    BepInEx.Configuration.AcceptableValueBase accept = entry.Description?.AcceptableValues;
                    // Every number has a range: a hand-typed NaN or negative in an unranged one went straight into the game
                    // (WeaponReturnSeconds: NaN never returned a dropped weapon). The internal revision counter is the exception.
                    if (accept == null && (entry.SettingType == typeof(float) || entry.SettingType == typeof(int)) && kv.Key.Key != "ConfigRevision")
                    {
                        bad.Add($"{kv.Key.Section}.{kv.Key.Key} is a number without a range");
                    }
                    if (accept == null)
                    {
                        continue;
                    }
                    ranged++;
                    if (!accept.IsValid(entry.DefaultValue))
                    {
                        bad.Add($"{kv.Key.Section}.{kv.Key.Key} default {entry.DefaultValue} not in {accept.ToDescriptionString()}");
                    }
                    Type t = accept.GetType();
                    if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(BepInEx.Configuration.AcceptableValueRange<>)
                        && t.GetProperty("MinValue").GetValue(accept) is IComparable min && min.CompareTo(t.GetProperty("MaxValue").GetValue(accept)) >= 0)
                    {
                        bad.Add($"{kv.Key.Section}.{kv.Key.Key} has an empty range");
                    }
                }
                Check(count > 50 && bad.Count == 0, $"Settings: {count} bound, {ranged} with a range, every default inside it"
                      + (bad.Count > 0 ? ": " + string.Join("; ", bad) : ""));
            }
            catch (System.Reflection.TargetInvocationException e)
            {
                Check(false, "Settings: binding threw " + e.InnerException);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        private static void DeadzoneTests(System.Reflection.Assembly mod)
        {
            Type input = mod.GetType("RavenfieldVR.Input.VRGameInput");
            System.Reflection.MethodInfo round = input?.GetMethod("ApplyDeadzone"), square = input?.GetMethod("ApplyDeadzoneSquare");
            Check(round != null && square != null, "Dead zones: ApplyDeadzone and ApplyDeadzoneSquare found");
            if (round == null || square == null)
            {
                return;
            }
            UnityEngine.Vector2 Round(float x, float y, float dz) => (UnityEngine.Vector2)round.Invoke(null, new object[] { new UnityEngine.Vector2(x, y), dz });
            UnityEngine.Vector2 Square(float x, float y, float dz) => (UnityEngine.Vector2)square.Invoke(null, new object[] { new UnityEngine.Vector2(x, y), dz });
            bool Near(UnityEngine.Vector2 v, float x, float y) => Math.Abs(v.x - x) < 0.002f && Math.Abs(v.y - y) < 0.002f;
            // A thumbstick (a round gate): nothing in the zone, full at the edge, starting from nothing after the zone.
            Check(Near(Round(0.05f, 0f, 0.1f), 0f, 0f) && Near(Round(1f, 0f, 0.1f), 1f, 0f) && Near(Round(0.55f, 0f, 0.1f), 0.5f, 0f)
                  && Round(0.101f, 0f, 0.1f).x < 0.01f, "Dead zone (thumbstick): none in the zone, full at the edge, continuous after it");
            UnityEngine.Vector2 diag = Round(0.7071f, 0.7071f, 0.1f);
            Check(Math.Abs(diag.magnitude - 1f) < 0.002f, $"Dead zone (thumbstick): a full diagonal stays on the circle ({diag.x:0.000}, {diag.y:0.000})");
            // The flight stick (a square gate, each axis its own throw): a corner is full roll and full pitch.
            Check(Near(Square(1f, 1f, 0.075f), 1f, 1f), $"Dead zone (flight stick): a full corner is full on both axes ({Square(1f, 1f, 0.075f).x:0.000})");
            Check(Near(Square(-1f, 0f, 0.075f), -1f, 0f) && Near(Square(0.05f, 0.05f, 0.075f), 0f, 0f) && Square(0.076f, 0f, 0.075f).x < 0.01f,
                  "Dead zone (flight stick): full on one axis, none in the zone, continuous after it");
            UnityEngine.Vector2 half = Square(0.5f, 0.5f, 0.075f);
            Check(half.x > 0.4f && half.x < 0.75f && Math.Abs(half.x - half.y) < 1e-4f, $"Dead zone (flight stick): half a corner is in between ({half.x:0.000})");
            // A stick read as NaN (a dropped device) is no push, not a NaN on to the game's movement.
            UnityEngine.Vector2 nan = Round(float.NaN, 0f, 0.1f);
            Check(nan.x == 0f && nan.y == 0f, $"Dead zone (thumbstick): a NaN stick is no push ({nan.x}, {nan.y})");
        }

        private static void SteeringTests(System.Reflection.Assembly mod)
        {
            System.Reflection.MethodInfo addTurn = mod.GetType("RavenfieldVR.Rig.CockpitControls")?.GetMethod("AddTurn",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Check(addTurn != null, "Steering: CockpitControls.AddTurn found");
            if (addTurn == null)
            {
                return;
            }
            float Turn(float turned, float fromDeg, float toDeg, float steerAtTake, float maxRotation) =>
                (float)addTurn.Invoke(null, new object[] { turned, Rim(fromDeg), Rim(toDeg), UnityEngine.Vector3.forward, steerAtTake, maxRotation });
            // A hand on the rim turned clockwise as the driver sees it (the wheel facing -forward), in 10 degree steps.
            float HandOverHand(float degrees, float steerAtTake, float maxRotation)
            {
                float turned = 0f;
                for (float a = 10f; a <= degrees + 0.01f; a += 10f)
                {
                    turned = Turn(turned, a - 10f, a, steerAtTake, maxRotation);
                }
                return turned;
            }
            float t270 = HandOverHand(270f, 0f, 360f);
            Check(Math.Abs(t270 + 270f) < 0.5f, $"Steering: 270 degrees hand over hand add up past half a turn ({t270:0.0}, not wrapped)");
            float locked = HandOverHand(270f, 0f, 120f);
            Check(Math.Abs(locked + 120f) < 0.01f, $"Steering: held at full lock past it ({locked:0.0})");
            float back = Turn(Turn(0f, 0f, 30f, 0f, 120f), 30f, 0f, 0f, 120f);
            Check(Math.Abs(back) < 0.01f, $"Steering: turned and back is straight ({back:0.00})");
            // Taken at half lock (steer 0.5, 100 degrees to lock): half a lock is left one way (+50), one and a half the other (-150).
            float ccw = Turn(0f, 0f, -80f, 0.5f, 100f), cw = HandOverHand(120f, 0.5f, 100f);
            Check(Math.Abs(ccw - 50f) < 0.01f && Math.Abs(cw + 120f) < 0.5f, $"Steering: the lock counts from where the wheel was taken ({ccw:0.0} one way, {cw:0.0} the other)");
        }

        /// <summary>A rim point <paramref name="deg"/> clockwise from the top, as the driver sees a wheel facing -forward.</summary>
        private static UnityEngine.Vector3 Rim(float deg)
        {
            float r = deg * (float)Math.PI / 180f;
            return new UnityEngine.Vector3((float)Math.Sin(r), (float)Math.Cos(r), 0f);
        }

        private static void InsideTests()
        {
            const string game = @"C:\Games\Ravenfield";
            Check(Installer.Inside(game, @"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll") == game + @"\BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll", "Inside: a plain path");
            Check(Installer.Inside(game, @"ravenfield_Data\Plugins\..\x.dll") == game + @"\ravenfield_Data\x.dll", "Inside: '..' that stays inside");
            Check(Installer.Inside(game, @"ravenfield_Data\..\..\x") == null, "Inside: zip-slip out of the folder");
            Check(Installer.Inside(game, @"..\Ravenfield2\x") == null, "Inside: a sibling folder with the same prefix");
            Check(Installer.Inside(game, @"C:\Windows\x") == null, "Inside: a rooted path");
            Check(Installer.Inside(game + @"\", @"BepInEx\x") == game + @"\BepInEx\x", "Inside: a root with a trailing separator");
            Check(Installer.Inside(game, "") == null && Installer.Inside(game, null) == null, "Inside: empty");
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CommandLineToArgvW(string cmdLine, out int argc);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr mem);

        /// <summary>A command line split the way the game's C runtime reads it (CommandLineToArgvW), the program name dropped.</summary>
        private static string[] SplitLikeWindows(string args)
        {
            IntPtr argv = CommandLineToArgvW("x.exe " + args, out int argc);
            var parts = new string[Math.Max(0, argc - 1)];
            for (int i = 1; i < argc; i++)
            {
                parts[i - 1] = System.Runtime.InteropServices.Marshal.PtrToStringUni(System.Runtime.InteropServices.Marshal.ReadIntPtr(argv, i * IntPtr.Size));
            }
            LocalFree(argv);
            return parts;
        }

        /// <summary>
        /// The Steam launcher, run on every launch: the graphics preset written into the mod's config in its own section with the
        /// rest of the file kept, its render scale set only when the preset changes, the game's arguments passed on unchanged
        /// (Windows' own splitting reads back exactly what was given) and -vr / -novr taken out as the choice.
        /// </summary>
        private static void LauncherTests()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-launcher-" + Guid.NewGuid().ToString("N"));
            string cfgDir = System.IO.Path.Combine(dir, "BepInEx", "config"), cfg = System.IO.Path.Combine(cfgDir, "com.qwavey.ravenfieldvr.cfg");
            try
            {
                // No config yet: the section and both entries are made.
                RavenfieldVR.Launcher.PluginConfig.SetGraphicsPreset(dir, "High");
                string made = System.IO.File.ReadAllText(cfg);
                Check(RavenfieldVR.Launcher.PluginConfig.GetGraphicsPreset(dir) == "High" && made.Contains("[Rendering]") && made.Contains("RenderScale = 1" + Environment.NewLine),
                      "Launcher: a missing config gets the preset and its render scale (" + made.Replace("\r\n", " | ") + ")");
                // A config BepInEx wrote: only the preset's two lines change, the comments, other sections and same-named keys elsewhere stay.
                string[] original =
                {
                    "## Settings file was created by plugin Ravenfield VR v1.0.0", "", "[Comfort]", "", "## Degrees per snap turn.", "SnapTurnAngle = 30", "",
                    "[Rendering]", "", "## Eye texture resolution multiplier", "# Setting type: Single", "RenderScale = 0.95", "", "GraphicsPreset = Medium",
                    "MirrorView = Right", "", "[Weapons]", "", "GraphicsPresetNote = keep", "RenderScale = 7"
                };
                System.IO.File.WriteAllLines(cfg, original);
                RavenfieldVR.Launcher.PluginConfig.SetGraphicsPreset(dir, "Ultra");
                string[] after = System.IO.File.ReadAllLines(cfg);
                var changed = new List<string>();
                for (int i = 0; i < Math.Max(original.Length, after.Length); i++)
                {
                    string a = i < original.Length ? original[i] : "(none)", b = i < after.Length ? after[i] : "(none)";
                    if (a != b)
                    {
                        changed.Add(a + " -> " + b);
                    }
                }
                Check(changed.Count == 2 && changed.Contains("RenderScale = 0.95 -> RenderScale = 1.2") && changed.Contains("GraphicsPreset = Medium -> GraphicsPreset = Ultra"),
                      "Launcher: a new preset changes only its own line and the render scale in [Rendering] (" + string.Join("; ", changed) + ")");
                // The same preset again: a render scale adjusted by hand stays.
                string[] tuned = (string[])after.Clone();
                tuned[Array.IndexOf(tuned, "RenderScale = 1.2")] = "RenderScale = 1.33";
                System.IO.File.WriteAllLines(cfg, tuned);
                RavenfieldVR.Launcher.PluginConfig.SetGraphicsPreset(dir, "Ultra");
                Check(Array.IndexOf(System.IO.File.ReadAllLines(cfg), "RenderScale = 1.33") >= 0, "Launcher: the same preset again keeps a render scale set by hand");

                // The game's arguments: quoted so Windows reads back each one as it was (spaces, quotes, trailing backslashes, empty).
                System.Reflection.MethodInfo quote = typeof(RavenfieldVR.Launcher.GameCommand).GetMethod("Quote", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                string[] given = { "-map", "island 2023", @"D:\Mods\", @"C:\a b\c\\", "say \"hi\"", "", @"x\""y", "-screen-width", "1920", @"\\server\share\" };
                string line = string.Join(" ", Array.ConvertAll(given, g => (string)quote.Invoke(null, new object[] { g })));
                string[] back = SplitLikeWindows(line);
                bool same = back.Length == given.Length;
                for (int i = 0; same && i < given.Length; i++)
                {
                    same = back[i] == given[i];
                }
                Check(same, "Launcher: the game's arguments read back by Windows exactly as given (" + line + " -> " + string.Join(" | ", back) + ")");
                // The choice: -vr / -novr taken out of what goes on to the game, any case.
                string exe = System.IO.Path.Combine(dir, "ravenfield.exe");
                System.IO.File.WriteAllText(exe, "");
                var cmd = RavenfieldVR.Launcher.GameCommand.FromArgs(new[] { exe, "-NOVR", "-map", "x" });
                Check(cmd.Requested == RavenfieldVR.Launcher.PlayMode.Flat && cmd.Args.Count == 2 && cmd.Args[0] == "-map" && cmd.GameDir == dir,
                      "Launcher: -novr is the choice, not passed on; Steam's own exe path is the game's folder");
                // The remembered choice: saved and read back as it was; a damaged file (a preset that is none, stray lines) keeps
                // what it can and asks again rather than throwing.
                var saved = RavenfieldVR.Launcher.LauncherSettings.Load(dir);
                saved.Mode = RavenfieldVR.Launcher.PlayMode.Flat;
                saved.Preset = "Low";
                saved.Remember = true;
                saved.Save();
                var read = RavenfieldVR.Launcher.LauncherSettings.Load(dir);
                // The preset shown is the mod's config's (Ultra, set above): one picked in the headset since is the newer choice, and the
                // launcher's own copy put it back on the next start (round 7, 2026-10-28). Its copy counts only with no config.
                Check(read.Mode == RavenfieldVR.Launcher.PlayMode.Flat && read.Preset == "Ultra" && read.Remember,
                      $"Launcher: the remembered choice reads back, with the config's preset (mode {read.Mode}, preset {read.Preset}, remember {read.Remember})");
                string cfgKept = System.IO.File.ReadAllText(cfg);
                System.IO.File.Delete(cfg);
                var noConfig = RavenfieldVR.Launcher.LauncherSettings.Load(dir);
                Check(noConfig.Preset == "Low", $"Launcher: with no config yet, its own remembered preset (got {noConfig.Preset})");
                System.IO.File.WriteAllText(System.IO.Path.Combine(cfgDir, "RavenfieldVR.launcher.ini"), "garbage\n=x\nmode=VR\npreset=Insane\nremember=yes\n");
                var damaged = RavenfieldVR.Launcher.LauncherSettings.Load(dir);
                Check(damaged.Mode == RavenfieldVR.Launcher.PlayMode.VR && damaged.Preset == "Medium" && !damaged.Remember,
                      $"Launcher: a damaged choice file keeps the defaults it cannot read (mode {damaged.Mode}, preset {damaged.Preset}, remember {damaged.Remember})");
                System.IO.File.WriteAllText(cfg, cfgKept);
            }
            catch (Exception e)
            {
                Check(false, "Launcher: threw " + e);
            }
            finally
            {
                try
                {
                    System.IO.Directory.Delete(dir, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        /// <summary>
        /// The setup's uninstall on a made-up install in a temporary folder, with a made-up Steam: the launcher kept while a
        /// launch option still starts it and removed when none does; the plugin folder, the launcher's log and (settings not
        /// kept) the config, overrides and launcher choice removed; another plugin's config and a BepInEx it did not install kept.
        /// </summary>
        private static void SetupUninstallTests()
        {
            foreach (bool inUse in new[] { true, false })
            {
                string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-uninstall-" + Guid.NewGuid().ToString("N"));
                string game = System.IO.Path.Combine(root, "game"), steam = System.IO.Path.Combine(root, "steam");
                try
                {
                    void Write(string rel, string text)
                    {
                        string p = System.IO.Path.Combine(game, rel);
                        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
                        System.IO.File.WriteAllText(p, text);
                    }
                    Write("ravenfield.exe", "");
                    Write(Installer.LauncherName, "launcher");
                    Write(@"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll", "mod");
                    Write(@"BepInEx\core\BepInEx.dll", "loader");
                    Write(@"BepInEx\RavenfieldVR-launcher.log", "log");
                    Write(@"BepInEx\config\com.qwavey.ravenfieldvr.cfg", "cfg");
                    Write(@"BepInEx\config\RavenfieldVR.weapons.json", "{}");
                    Write(@"BepInEx\config\RavenfieldVR.launcher.ini", "mode=VR");
                    Write(@"BepInEx\config\other.plugin.cfg", "keep");
                    Write(Installer.ManifestRelative, "version=test\ninstalledBepInEx=False\nbackup=\nadded=" + Installer.LauncherName
                                                      + "\nadded=BepInEx\\plugins\\RavenfieldVR\\RavenfieldVR.dll\n");
                    string cfgDir = System.IO.Path.Combine(steam, "userdata", "12345", "config");
                    System.IO.Directory.CreateDirectory(cfgDir);
                    string option = inUse ? "\\\"" + game.Replace("\\", "\\\\") + "\\\\" + Installer.LauncherName + "\\\" %command%" : "";
                    System.IO.File.WriteAllText(System.IO.Path.Combine(cfgDir, "localconfig.vdf"),
                        "\"UserLocalConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"Valve\"\n\t\t{\n\t\t\t\"Steam\"\n\t\t\t{\n\t\t\t\t\"apps\"\n\t\t\t\t{\n\t\t\t\t\t\"636480\"\n\t\t\t\t\t{\n"
                        + "\t\t\t\t\t\t\"LaunchOptions\"\t\t\"" + option + "\"\n\t\t\t\t\t}\n\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n}\n");
                    Installer.SteamDirOverride = steam;
                    var log = new List<string>();
                    new Installer(log.Add).Uninstall(game, keepSettings: false);
                    bool Has(string rel) => System.IO.File.Exists(System.IO.Path.Combine(game, rel)) || System.IO.Directory.Exists(System.IO.Path.Combine(game, rel));
                    Check(Has(Installer.LauncherName) == inUse && !Has(@"BepInEx\plugins\RavenfieldVR") && !Has(@"BepInEx\RavenfieldVR-launcher.log")
                          && !Has(@"BepInEx\config\com.qwavey.ravenfieldvr.cfg") && !Has(@"BepInEx\config\RavenfieldVR.weapons.json")
                          && !Has(@"BepInEx\config\RavenfieldVR.launcher.ini") && Has(@"BepInEx\config\other.plugin.cfg") && Has(@"BepInEx\core\BepInEx.dll"),
                          $"Setup uninstall (launch option {(inUse ? "set" : "not set")}): launcher {(Has(Installer.LauncherName) ? "kept" : "removed")}, the mod's files and settings gone, "
                          + "another plugin's config and BepInEx it did not install kept (" + string.Join(" | ", log) + ")");
                }
                catch (Exception e)
                {
                    Check(false, "Setup uninstall: threw " + e);
                }
                finally
                {
                    Installer.SteamDirOverride = null;
                    try
                    {
                        System.IO.Directory.Delete(root, true);
                    }
                    catch (System.IO.IOException)
                    {
                    }
                }
            }
        }

        /// <summary>A file in use stops an uninstall part way: its record comes back, so a second try finishes the job.</summary>
        private static void SetupStoppedUninstallTests()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-stopped-" + Guid.NewGuid().ToString("N"));
            string game = System.IO.Path.Combine(root, "game"), steam = System.IO.Path.Combine(root, "steam");
            try
            {
                void Write(string rel, string text)
                {
                    string p = System.IO.Path.Combine(game, rel);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
                    System.IO.File.WriteAllText(p, text);
                }
                Write("ravenfield.exe", "");
                Write(@"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll", "mod");
                Write(@"BepInEx\core\BepInEx.dll", "loader");
                Write(@"BepInEx\LogOutput.log", "log");
                Write(Installer.ManifestRelative, "version=test\ninstalledBepInEx=True\nadded=BepInEx\\core\\BepInEx.dll\nadded=BepInEx\\plugins\\RavenfieldVR\\RavenfieldVR.dll\n");
                System.IO.Directory.CreateDirectory(steam);
                Installer.SteamDirOverride = steam;
                var log = new List<string>();
                var installer = new Installer(log.Add);
                bool stopped = false;
                using (System.IO.File.Open(System.IO.Path.Combine(game, @"BepInEx\LogOutput.log"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
                {
                    try
                    {
                        installer.Uninstall(game, keepSettings: false);
                    }
                    catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
                    {
                        stopped = true;
                    }
                }
                Check(stopped && System.IO.File.Exists(System.IO.Path.Combine(game, Installer.ManifestRelative)),
                      "Setup uninstall stopped by a file in use: its record is back (" + string.Join(" | ", log) + ")");
                installer.Uninstall(game, keepSettings: false);
                Check(!System.IO.Directory.Exists(System.IO.Path.Combine(game, "BepInEx")), "Setup uninstall tried again: it finishes (" + string.Join(" | ", log) + ")");
            }
            catch (Exception e)
            {
                Check(false, "Setup stopped uninstall: threw " + e);
            }
            finally
            {
                Installer.SteamDirOverride = null;
                try
                {
                    System.IO.Directory.Delete(root, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        /// <summary>
        /// An uninstall stopped part way and tried again (2026-11-11): the install had replaced another tool's winhttp.dll. The first
        /// try puts the original back and stops at a file of BepInEx that is in use; the second must leave that original where it is.
        /// With the backup copies deleted before the stop, the second try had none to put back, took the file for BepInEx's own and
        /// deleted it: gone from the game and from the backups.
        /// </summary>
        private static void SetupRetriedUninstallLoaderTests()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-retry-" + Guid.NewGuid().ToString("N"));
            string game = System.IO.Path.Combine(root, "game"), steam = System.IO.Path.Combine(root, "steam");
            try
            {
                void Write(string rel, string text)
                {
                    string p = System.IO.Path.Combine(game, rel);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
                    System.IO.File.WriteAllText(p, text);
                }
                Write("ravenfield.exe", "");
                Write("winhttp.dll", "bepinex's loader");
                Write(@"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll", "mod");
                Write(@"BepInEx\core\BepInEx.dll", "loader");
                Write(@"BepInEx\LogOutput.log", "a log the record does not know of");
                Write(@"RavenfieldVR-backup\20261111-000000\winhttp.dll", "the other tool's original");
                Write(Installer.ManifestRelative, "version=test\ninstalledBepInEx=True\nbackup=RavenfieldVR-backup\\20261111-000000\n"
                                                  + "added=BepInEx\\core\\BepInEx.dll\nadded=BepInEx\\plugins\\RavenfieldVR\\RavenfieldVR.dll\nreplaced=winhttp.dll\n");
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(steam, "userdata"));
                Installer.SteamDirOverride = steam;
                var log = new List<string>();
                bool threw = false;
                // A file of BepInEx held open, as another tool would hold it: one the record does not list, so the stop comes
                // late, when BepInEx's folder is taken away (after the originals were put back).
                using (new System.IO.FileStream(System.IO.Path.Combine(game, @"BepInEx\LogOutput.log"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
                {
                    try
                    {
                        new Installer(log.Add).Uninstall(game, keepSettings: false);
                    }
                    catch (Exception)
                    {
                        threw = true;
                    }
                }
                string loader = System.IO.Path.Combine(game, "winhttp.dll");
                Check(threw && System.IO.File.Exists(System.IO.Path.Combine(game, Installer.ManifestRelative)),
                      "Setup retried uninstall: the first try stops at the file in use and keeps its record (" + string.Join(" | ", log) + ")");
                log.Clear();
                new Installer(log.Add).Uninstall(game, keepSettings: false);
                Check(System.IO.File.Exists(loader) && System.IO.File.ReadAllText(loader) == "the other tool's original",
                      "Setup retried uninstall: the other tool's winhttp.dll is there after the second try ("
                      + (System.IO.File.Exists(loader) ? System.IO.File.ReadAllText(loader) : "GONE") + "; " + string.Join(" | ", log) + ")");
                Check(!System.IO.Directory.Exists(System.IO.Path.Combine(game, "BepInEx")), "Setup retried uninstall: BepInEx is gone after the second try");
            }
            catch (Exception e)
            {
                Check(false, "Setup retried uninstall: threw " + e);
            }
            finally
            {
                Installer.SteamDirOverride = null;
                try
                {
                    System.IO.Directory.Delete(root, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        /// <summary>
        /// Round 7 (2026-10-28): "Keep my settings" keeps BepInEx when the game never wrote the mod's config (the launcher's choice
        /// went with it), a Steam config that cannot be read keeps the launcher (it may still start it), and a backup copy put back
        /// is deleted with its emptied folders (each conflict left another folder of them).
        /// </summary>
        private static void SetupKeepAndRestoreTests()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-keep-" + Guid.NewGuid().ToString("N"));
            string game = System.IO.Path.Combine(root, "game"), steam = System.IO.Path.Combine(root, "steam");
            try
            {
                void Write(string rel, string text)
                {
                    string p = System.IO.Path.Combine(game, rel);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
                    System.IO.File.WriteAllText(p, text);
                }
                Write("ravenfield.exe", "");
                Write(Installer.LauncherName, "launcher");
                Write(@"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll", "mod");
                Write(@"BepInEx\core\BepInEx.dll", "loader");
                Write(@"BepInEx\config\RavenfieldVR.launcher.ini", "mode=VR"); // (no com.qwavey.ravenfieldvr.cfg: the game never ran)
                Write(@"ravenfield_Data\keep.dat", "modded");
                Write(@"RavenfieldVR-backup\20261028-000000\ravenfield_Data\keep.dat", "original");
                Write(Installer.ManifestRelative, "version=test\ninstalledBepInEx=True\nbackup=RavenfieldVR-backup\\20261028-000000\nadded=" + Installer.LauncherName
                                                  + "\nadded=BepInEx\\core\\BepInEx.dll\nadded=BepInEx\\plugins\\RavenfieldVR\\RavenfieldVR.dll\nreplaced=ravenfield_Data\\keep.dat\n");
                string cfgDir = System.IO.Path.Combine(steam, "userdata", "12345", "config");
                System.IO.Directory.CreateDirectory(cfgDir);
                // Cut short mid-write (Steam stopped while writing it): it cannot be parsed.
                System.IO.File.WriteAllText(System.IO.Path.Combine(cfgDir, "localconfig.vdf"), "\"UserLocalConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"Val");
                Installer.SteamDirOverride = steam;
                var log = new List<string>();
                new Installer(log.Add).Uninstall(game, keepSettings: true);
                bool Has(string rel) => System.IO.File.Exists(System.IO.Path.Combine(game, rel)) || System.IO.Directory.Exists(System.IO.Path.Combine(game, rel));
                string all = string.Join(" | ", log);
                Check(Has(@"BepInEx\core\BepInEx.dll") && Has(@"BepInEx\config\RavenfieldVR.launcher.ini"),
                      "Setup uninstall, settings kept with no mod config yet: BepInEx and the launcher's choice kept (" + all + ")");
                Check(Has(Installer.LauncherName), "Setup uninstall: an unreadable Steam config keeps the launcher (" + all + ")");
                Check(Has(@"ravenfield_Data\keep.dat") && System.IO.File.ReadAllText(System.IO.Path.Combine(game, @"ravenfield_Data\keep.dat")) == "original"
                      && !Has(@"RavenfieldVR-backup"), "Setup uninstall: the original put back and its backup copy and emptied folders gone (" + all + ")");
            }
            catch (Exception e)
            {
                Check(false, "Setup keep and restore: threw " + e);
            }
            finally
            {
                Installer.SteamDirOverride = null;
                try
                {
                    System.IO.Directory.Delete(root, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        /// <summary>
        /// A BepInEx 5 whose loader beside the game is gone: the install adds the loader (else nothing loads) and keeps that
        /// BepInEx's core; Uninstall leaves the loader for it.
        /// </summary>
        private static void SetupMissingLoaderTests()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-noloader-" + Guid.NewGuid().ToString("N"));
            string game = System.IO.Path.Combine(root, "game"), steam = System.IO.Path.Combine(root, "steam");
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(game, @"BepInEx\core"));
                System.IO.Directory.CreateDirectory(steam);
                System.IO.File.WriteAllText(System.IO.Path.Combine(game, "ravenfield.exe"), "");
                string core = System.IO.Path.Combine(game, @"BepInEx\core\BepInEx.dll"), winhttp = System.IO.Path.Combine(game, "winhttp.dll");
                System.IO.File.WriteAllText(core, "the user's BepInEx");
                Installer.SteamDirOverride = steam;
                var log = new List<string>();
                var installer = new Installer(log.Add);
                installer.Install(game);
                string record = System.IO.File.ReadAllText(System.IO.Path.Combine(game, Installer.ManifestRelative));
                Check(System.IO.File.Exists(winhttp) && System.IO.File.ReadAllText(core) == "the user's BepInEx" && record.Contains("installedBepInEx=False"),
                      "Setup missing loader: the loader is added and that BepInEx's core kept (" + string.Join(" | ", log) + ")");
                log.Clear();
                installer.Install(game); // an update or repair over it: the loader it added stays (it was removed as no longer in the release)
                Check(System.IO.File.Exists(winhttp) && System.IO.File.ReadAllText(System.IO.Path.Combine(game, Installer.ManifestRelative)).Contains("added=winhttp.dll"),
                      "Setup missing loader: installing again keeps the loader it added, and its record (" + string.Join(" | ", log) + ")");
                installer.Uninstall(game, keepSettings: false);
                Check(System.IO.File.Exists(winhttp) && System.IO.File.Exists(core), "Setup missing loader: Uninstall leaves BepInEx and the loader it now needs");
            }
            catch (Exception e)
            {
                Check(false, "Setup missing loader: threw " + e.Message);
            }
            finally
            {
                Installer.SteamDirOverride = null;
                try
                {
                    System.IO.Directory.Delete(root, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        /// <summary>Release versions compare as numbers part by part (the setup's Update / Downgrade label and the version list's order).</summary>
        private static void VersionCompareTests()
        {
            foreach ((string a, string b, int sign) in new[]
            {
                ("1.11.0", "1.10.2", 1), ("1.10.0", "1.9.9", 1), ("1.9.0", "1.10.0", -1), ("1.11", "1.11.0", 0),
                ("2.0.0", "1.99.99", 1), ("1.0.0", "1.0.0", 0), ("1.10.10", "1.10.9", 1),
            })
            {
                int got = Math.Sign(GitHub.CompareVersions(a, b));
                Check(got == sign, $"Versions: {a} vs {b} compares {got} (want {sign})");
            }
        }

        /// <summary>A game folder as typed or pasted: Explorer's "Copy as path" quotes, spaces and a trailing separator come off; a relative one is made absolute.</summary>
        private static void GamePathTests()
        {
            string game = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr game " + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(game);
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(game, "ravenfield.exe"), "");
                foreach (string typed in new[] { "\"" + game + "\"", "  " + game + "\\ ", " \"" + game + "\\\" " })
                {
                    string got = Installer.GamePath(typed);
                    Check(got == game && Installer.IsRavenfieldFolder(got), $"Game path: {Show(typed)} -> {Show(got)}");
                }
                Check(System.IO.Path.IsPathRooted(Installer.GamePath(@"some\relative")), "Game path: a relative folder is made absolute");
                Check(Installer.GamePath(@"C:\") == @"C:\", "Game path: a drive's root keeps its separator");
                Check(!Installer.IsRavenfieldFolder("a\"b<c") && Installer.GamePath("a\"b<c") == "a\"b<c", "Game path: invalid characters are no game folder, and do not throw");
            }
            finally
            {
                System.IO.Directory.Delete(game, true);
            }
        }

        /// <summary>
        /// A game that had another tool's own winhttp.dll (no BepInEx): installed over, then uninstalled. With BepInEx kept (the
        /// settings kept) BepInEx's loader stays, so BepInEx still loads; with BepInEx removed the tool's original comes back and
        /// is not deleted with BepInEx's loader.
        /// </summary>
        private static void SetupForeignLoaderTests()
        {
            foreach (bool keep in new[] { true, false })
            {
                string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-loader-" + Guid.NewGuid().ToString("N"));
                string game = System.IO.Path.Combine(root, "game"), steam = System.IO.Path.Combine(root, "steam");
                try
                {
                    System.IO.Directory.CreateDirectory(game);
                    System.IO.Directory.CreateDirectory(steam);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(game, "ravenfield.exe"), "");
                    string winhttp = System.IO.Path.Combine(game, "winhttp.dll");
                    System.IO.File.WriteAllText(winhttp, "other tool");
                    Installer.SteamDirOverride = steam;
                    var log = new List<string>();
                    var installer = new Installer(log.Add);
                    installer.Install(game);
                    string record = System.IO.File.ReadAllText(System.IO.Path.Combine(game, Installer.ManifestRelative));
                    Check(record.Contains("replaced=winhttp.dll") && System.IO.File.ReadAllText(winhttp) == "doorstop",
                          $"Setup loader ({(keep ? "kept" : "removed")}): the other tool's winhttp.dll is backed up and replaced by BepInEx's");
                    if (keep)
                    {
                        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(game, @"BepInEx\config"));
                        System.IO.File.WriteAllText(System.IO.Path.Combine(game, @"BepInEx\config\com.qwavey.ravenfieldvr.cfg"), "cfg");
                    }
                    log.Clear();
                    installer.Uninstall(game, keepSettings: keep);
                    string now = System.IO.File.Exists(winhttp) ? System.IO.File.ReadAllText(winhttp) : "(none)";
                    Check(keep ? now == "doorstop" && System.IO.File.Exists(System.IO.Path.Combine(game, @"BepInEx\core\BepInEx.dll"))
                               : now == "other tool" && !System.IO.Directory.Exists(System.IO.Path.Combine(game, "BepInEx")),
                          keep ? $"Setup loader (BepInEx kept): BepInEx's winhttp.dll stays so BepInEx still loads (now '{now}'; {string.Join(" | ", log)})"
                               : $"Setup loader (BepInEx removed): the other tool's winhttp.dll is back, not deleted (now '{now}'; {string.Join(" | ", log)})");
                }
                catch (Exception e)
                {
                    Check(false, "Setup loader: threw " + e);
                }
                finally
                {
                    Installer.SteamDirOverride = null;
                    try
                    {
                        System.IO.Directory.Delete(root, true);
                    }
                    catch (System.IO.IOException)
                    {
                    }
                }
            }
        }

        /// <summary>
        /// A first install that stops part way (an original it replaces is locked by another program): it leaves a record of
        /// what it changed, so Uninstall then puts the game back, and installing again records the files the failed attempt had
        /// already written (identical to the release's, they were taken for the game's own and never removed).
        /// </summary>
        private static void SetupInterruptedInstallTests()
        {
            foreach (bool retry in new[] { false, true })
            {
                string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-stopped-" + Guid.NewGuid().ToString("N"));
                string game = System.IO.Path.Combine(root, "game"), steam = System.IO.Path.Combine(root, "steam");
                string what = retry ? "installed again" : "uninstalled";
                try
                {
                    System.IO.Directory.CreateDirectory(game);
                    System.IO.Directory.CreateDirectory(steam);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(game, "ravenfield.exe"), "");
                    string winhttp = System.IO.Path.Combine(game, "winhttp.dll");
                    System.IO.File.WriteAllText(winhttp, "other tool");
                    Installer.SteamDirOverride = steam;
                    var log = new List<string>();
                    var installer = new Installer(log.Add);
                    bool stopped = false;
                    using (new System.IO.FileStream(winhttp, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read))
                    {
                        try
                        {
                            installer.Install(game);
                        }
                        catch (System.IO.IOException)
                        {
                            stopped = true;
                        }
                    }
                    Check(stopped, $"Setup stopped install ({what}): the install stops at the locked winhttp.dll");
                    string recordPath = System.IO.Path.Combine(game, Installer.ManifestRelative);
                    log.Clear();
                    if (retry)
                    {
                        installer.Install(game);
                        string record = System.IO.File.Exists(recordPath) ? System.IO.File.ReadAllText(recordPath) : "";
                        Check(record.Contains(@"added=BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll") && record.Contains("replaced=winhttp.dll")
                              && !record.Contains("incomplete"),
                              $"Setup stopped install (installed again): the record has the files the failed attempt wrote and the original it backed up ({string.Join(" | ", log)})");
                    }
                    else
                    {
                        installer.Uninstall(game, keepSettings: false);
                        string now = System.IO.File.Exists(winhttp) ? System.IO.File.ReadAllText(winhttp) : "(none)";
                        Check(now == "other tool" && !System.IO.File.Exists(System.IO.Path.Combine(game, @"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll")),
                              $"Setup stopped install (uninstalled): Uninstall puts the game back (winhttp.dll '{now}'; {string.Join(" | ", log)})");
                    }
                }
                catch (Exception e)
                {
                    Check(false, $"Setup stopped install ({what}): threw " + e.Message);
                }
                finally
                {
                    Installer.SteamDirOverride = null;
                    try
                    {
                        System.IO.Directory.Delete(root, true);
                    }
                    catch (System.IO.IOException)
                    {
                    }
                }
            }
        }

        /// <summary>
        /// An update from a payload that is no whole release (bytes that are no zip, the release zip cut off half way, a zip
        /// without the plugin): refused before anything changes, the installed mod and its record left as they were.
        /// </summary>
        private static void SetupBadPayloadTests()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-payload-" + Guid.NewGuid().ToString("N"));
            string game = System.IO.Path.Combine(root, "game");
            try
            {
                System.IO.Directory.CreateDirectory(game);
                System.IO.File.WriteAllText(System.IO.Path.Combine(game, "ravenfield.exe"), "");
                var installer = new Installer(_ => { });
                installer.Install(game);
                byte[] release;
                using (System.IO.Stream s = typeof(Installer).Assembly.GetManifestResourceStream("RavenfieldVR.Setup.payload.zip"))
                using (var m = new System.IO.MemoryStream())
                {
                    s.CopyTo(m);
                    release = m.ToArray();
                }
                byte[] empty;
                using (var m = new System.IO.MemoryStream())
                {
                    using (var z = new System.IO.Compression.ZipArchive(m, System.IO.Compression.ZipArchiveMode.Create, true))
                    {
                        using (var w = new System.IO.StreamWriter(z.CreateEntry("readme.txt").Open()))
                        {
                            w.Write("no plugin");
                        }
                    }
                    empty = m.ToArray();
                }
                string plugin = System.IO.Path.Combine(game, @"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll");
                string recordPath = System.IO.Path.Combine(game, Installer.ManifestRelative);
                string record = System.IO.File.ReadAllText(recordPath);
                var bad = new[]
                {
                    ("bytes that are no zip", System.Text.Encoding.ASCII.GetBytes("<html>404 Not Found</html>")),
                    ("the release cut off half way", release.Take(release.Length / 2).ToArray()),
                    ("a zip without the plugin", empty),
                };
                foreach ((string what, byte[] bytes) in bad)
                {
                    string error = null;
                    try
                    {
                        installer.InstallFrom(game, () => new System.IO.MemoryStream(bytes), "9.9.9");
                    }
                    catch (InvalidOperationException e)
                    {
                        error = e.Message;
                    }
                    Check(error != null && error.Contains("Nothing was changed") && System.IO.File.Exists(plugin) && System.IO.File.ReadAllText(recordPath) == record,
                          $"Setup payload ({what}): refused before the installed mod is touched ({error ?? "installed"})");
                }
            }
            catch (Exception e)
            {
                Check(false, "Setup payload: threw " + e);
            }
            finally
            {
                try
                {
                    System.IO.Directory.Delete(root, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        /// <summary>
        /// A game moved after the install (Steam's "Move install folder"): Uninstall from the new place still puts the original it
        /// replaced back. The record keeps its backup folder relative to the game; an older record's absolute path is followed to
        /// the same folder under the moved game.
        /// </summary>
        private static void SetupMovedGameTests()
        {
            foreach (bool legacy in new[] { false, true })
            {
                string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-moved-" + Guid.NewGuid().ToString("N"));
                string game = System.IO.Path.Combine(root, "game"), moved = System.IO.Path.Combine(root, "moved"), steam = System.IO.Path.Combine(root, "steam");
                string what = legacy ? "an older record's absolute backup path" : "the record's relative backup path";
                try
                {
                    System.IO.Directory.CreateDirectory(game);
                    System.IO.Directory.CreateDirectory(steam);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(game, "ravenfield.exe"), "");
                    System.IO.File.WriteAllText(System.IO.Path.Combine(game, "winhttp.dll"), "other tool");
                    Installer.SteamDirOverride = steam;
                    var log = new List<string>();
                    var installer = new Installer(log.Add);
                    installer.Install(game);
                    string recordPath = System.IO.Path.Combine(game, Installer.ManifestRelative);
                    string[] record = System.IO.File.ReadAllLines(recordPath);
                    string backupLine = record.FirstOrDefault(l => l.StartsWith("backup=")) ?? "";
                    if (!legacy)
                    {
                        Check(backupLine.StartsWith(@"backup=RavenfieldVR-backup\"), "Setup moved game: the record keeps its backup folder relative to the game (" + backupLine + ")");
                    }
                    else
                    {
                        System.IO.File.WriteAllLines(recordPath, record.Select(l => l.StartsWith("backup=") ? "backup=" + System.IO.Path.Combine(game, l.Substring(7)) : l));
                    }
                    System.IO.Directory.Move(game, moved);
                    log.Clear();
                    installer.Uninstall(moved, keepSettings: false);
                    string winhttp = System.IO.Path.Combine(moved, "winhttp.dll");
                    string now = System.IO.File.Exists(winhttp) ? System.IO.File.ReadAllText(winhttp) : "(none)";
                    Check(now == "other tool", $"Setup moved game ({what}): Uninstall puts the original back (now '{now}'; {string.Join(" | ", log)})");
                }
                catch (Exception e)
                {
                    Check(false, $"Setup moved game ({what}): threw " + e);
                }
                finally
                {
                    Installer.SteamDirOverride = null;
                    try
                    {
                        System.IO.Directory.Delete(root, true);
                    }
                    catch (System.IO.IOException)
                    {
                    }
                }
            }
        }

        /// <summary>
        /// The setup's install of its embedded release (here run-tests.ps1's small payload) into a temporary folder: a fresh install
        /// writes the plugin, BepInEx, the launcher and the record, and a zip entry that climbs out of the game folder is skipped,
        /// never written beside it (zip slip); an upgrade over it removes a file the earlier install added that this one has not.
        /// </summary>
        private static void SetupInstallTests()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-setup-install-" + Guid.NewGuid().ToString("N"));
            string game = System.IO.Path.Combine(root, "game");
            try
            {
                System.IO.Directory.CreateDirectory(game);
                System.IO.File.WriteAllText(System.IO.Path.Combine(game, "ravenfield.exe"), "");
                var log = new List<string>();
                var installer = new Installer(log.Add);
                installer.Install(game);
                bool Has(string rel) => System.IO.File.Exists(System.IO.Path.Combine(game, rel));
                string record = System.IO.File.ReadAllText(System.IO.Path.Combine(game, Installer.ManifestRelative));
                Check(Has(@"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll") && Has(@"BepInEx\core\BepInEx.dll") && Has(Installer.LauncherName)
                      && record.Contains("installedBepInEx=True") && record.Contains("added=" + Installer.LauncherName),
                      "Setup install: a fresh install writes the plugin, BepInEx, the launcher and its record (" + string.Join(" | ", log) + ")");
                Check(!System.IO.File.Exists(System.IO.Path.Combine(root, "outside.txt")) && log.Exists(l => l.Contains("outside the game folder")),
                      "Setup install: a zip entry that climbs out of the game folder is skipped, not written beside it");
                // An upgrade: the record names a file this release no longer has; it goes.
                System.IO.File.WriteAllText(System.IO.Path.Combine(game, "old_part.txt"), "old");
                System.IO.File.AppendAllText(System.IO.Path.Combine(game, Installer.ManifestRelative), "added=old_part.txt\n");
                log.Clear();
                installer.Install(game);
                Check(!Has("old_part.txt") && Has(@"BepInEx\plugins\RavenfieldVR\RavenfieldVR.dll") && log.Exists(l => l.StartsWith("Updating")),
                      "Setup install: an upgrade removes what the earlier install added and this one has not (" + string.Join(" | ", log) + ")");
            }
            catch (Exception e)
            {
                Check(false, "Setup install: threw " + e);
            }
            finally
            {
                try
                {
                    System.IO.Directory.Delete(root, true);
                }
                catch (System.IO.IOException)
                {
                }
            }
        }

        private static void VdfTests()
        {
            const string text = "\"UserLocalConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"LaunchOptions\"\t\t\"\\\"C:\\\\x\\\\RavenfieldVR-Launcher.exe\\\" %command%\"\n\t}\n}\n";
            VdfNode root = Vdf.Parse(text);
            VdfNode store = root.Child("UserLocalConfigStore");
            VdfNode option = store?.Child("Software")?.Child("LaunchOptions");
            Check(option != null && Vdf.Unescape(option.RawValue) == "\"C:\\x\\RavenfieldVR-Launcher.exe\" %command%", "Vdf: an escaped value read back");
            Check(Vdf.Parse(Vdf.Serialize(root)).Child("UserLocalConfigStore")?.Child("Software")?.Child("LaunchOptions")?.RawValue == option?.RawValue,
                  "Vdf: a round trip keeps the value");
            // A file cut short (Steam stopped mid-write) is a FormatException, never an index error.
            // A '}' outside any block too: parsed as the end, the rest of the file was dropped when it was written back.
            foreach (string cut in new[] { "\"a\" \"b", "\"a\" \"b\\", "\"a\"", "\"a\" {", "\"", "\"a\" { \"b\" \"c\"", "\"a\" { } } \"rest\" { \"b\" \"c\" }" })
            {
                Type thrown = null;
                try
                {
                    Vdf.Parse(cut);
                }
                catch (Exception e)
                {
                    thrown = e.GetType();
                }
                Check(thrown == typeof(FormatException), $"Vdf: truncated {Show(cut)} gives a FormatException (got {(thrown != null ? thrown.Name : "none")})");
            }
        }

        private static void BindingsTests()
        {
            const string right = "{ \"name\": \"Ravenfield VR default\", \"sources\": [ { \"path\": \"/user/hand/right/input/a\" }, { \"path\": \"/user/hand/left/input/trigger\" }, { \"path\": \"/user/hand/left/input/y\" } ] }";
            string touch = BindingsWriter.MirrorToLeftHanded(right, "oculus_touch");
            Check(touch.Contains("\"path\": \"/user/hand/left/input/x\""), "Bindings: Touch's A on the right becomes X on the left");
            Check(touch.Contains("\"path\": \"/user/hand/right/input/trigger\""), "Bindings: the left trigger becomes the right one");
            Check(touch.Contains("\"path\": \"/user/hand/right/input/b\""), "Bindings: Touch's Y on the left becomes B on the right");
            Check(touch.Contains("Ravenfield VR left-handed") && !touch.Contains("Ravenfield VR default"), "Bindings: the name says left-handed");
            string index = BindingsWriter.MirrorToLeftHanded(right, "knuckles");
            Check(index.Contains("\"path\": \"/user/hand/left/input/a\""), "Bindings: an Index controller's A stays A (no letter faces)");
            const string described = "{ \"name\": \"Ravenfield VR default\", \"description\": \"Right hand shoots, left hand moves. B: drop magazine. A: slide release. X: squad orders. Y: map.\", \"sources\": [] }";
            string touchText = BindingsWriter.MirrorToLeftHanded(described, "oculus_touch");
            Check(touchText.Contains("Y: drop magazine. X: slide release. A: squad orders. B: map."), "Bindings: Touch's description names the mirrored buttons");
            Check(touchText.Contains("Left hand shoots, right hand moves"), "Bindings: the description says which hand shoots");
            Check(BindingsWriter.MirrorToLeftHanded(described, "knuckles").Contains("B: drop magazine. A: slide release."), "Bindings: an Index description keeps its letters");
            const string hands = "{ \"name\": \"Ravenfield VR default\", \"description\": \"Right B: drop magazine, right A: slide. Left stick hold: scoreboard. LEFT menu.\", \"sources\": [ { \"path\": \"/user/hand/left/input/trackpad\" } ] }";
            string indexText = BindingsWriter.MirrorToLeftHanded(hands, "knuckles");
            Check(indexText.Contains("Left B: drop magazine, left A: slide. Right stick hold: scoreboard. RIGHT menu."), "Bindings: every controller's description names the mirrored hands, in their case");
            Check(indexText.Contains("\"path\": \"/user/hand/right/input/trackpad\""), "Bindings: the hand words' swap leaves the mirrored paths as they are");
        }

        /// <summary>
        /// The "Ravenfield VR" library item in a shortcuts.vdf (made here, laid out as Steam writes one, with another game's shortcut
        /// in it): added once, the same again changes nothing, and taken out it leaves the file byte for byte as it was.
        /// </summary>
        private static void LibraryShortcutTests()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-shortcuts-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                var b = new List<byte>();
                void Txt(string t) { b.AddRange(System.Text.Encoding.UTF8.GetBytes(t)); b.Add(0); }
                b.Add(0); Txt("shortcuts");
                b.Add(0); Txt("0");
                b.Add(2); Txt("appid"); b.AddRange(BitConverter.GetBytes(unchecked((int)0x81efca5f)));
                b.Add(1); Txt("AppName"); Txt("Other Game");
                b.Add(1); Txt("Exe"); Txt("\"C:\\Games\\Other.exe\"");
                b.Add(2); Txt("LastPlayTime"); b.AddRange(BitConverter.GetBytes(1790511303));
                b.Add(3); Txt("Volume"); b.AddRange(BitConverter.GetBytes(0.5f));
                b.Add(5); Txt("Wide"); b.AddRange(System.Text.Encoding.Unicode.GetBytes("ab")); b.Add(0); b.Add(0);
                b.Add(10); Txt("Big"); b.AddRange(BitConverter.GetBytes(1234567890123L));
                b.Add(0); Txt("tags"); b.Add(8);
                b.Add(8);
                b.Add(8); b.Add(8);
                byte[] original = b.ToArray();
                string file = System.IO.Path.Combine(dir, "shortcuts.vdf");
                System.IO.File.WriteAllBytes(file, original);
                const string launcher = @"C:\Games\Ravenfield\RavenfieldVR-Launcher.exe";

                Check(SteamLibraryShortcut.ApplyToFile(file, launcher), "Library item: added to a shortcuts.vdf with another game in it");
                Check(SteamLibraryShortcut.IsPresent(file), "Library item: read back as there");
                var root = SteamLibraryShortcut.Read(System.IO.File.ReadAllBytes(file));
                var list = root.Child("shortcuts");
                Check(list != null && list.Children.Count == 2 && list.Children[1].Name == "1", "Library item: the next number after the other game's");
                Check(list.Children[0].Child("AppName").Text == "Other Game", "Library item: the other game's shortcut kept");
                var mine = list.Children[1];
                Check(mine.Child("LaunchOptions").Text == "-vr" && mine.Child("OpenVR").Number == 1, "Library item: starts VR (-vr) and is in SteamVR's library");
                Check(mine.Child("Exe").Text == "\"" + launcher + "\"", "Library item: the launcher, quoted as Steam writes it");
                Check(mine.Child("appid").Number < 0, "Library item: its id has the top bit set, as Steam's shortcut ids");
                Check(!SteamLibraryShortcut.ApplyToFile(file, launcher), "Library item: added again, the file is not touched");
                Check(SteamLibraryShortcut.RemoveFromFile(file), "Library item: taken out");
                Check(System.IO.File.ReadAllBytes(file).SequenceEqual(original), "Library item: taken out, the file is byte for byte as it was");
                Check(!SteamLibraryShortcut.RemoveFromFile(file), "Library item: taking it out again changes nothing");

                // Renamed in Steam: still found (no second item), its name and id kept; the path in other letter case is the same item.
                SteamLibraryShortcut.ApplyToFile(file, launcher);
                var renamed = SteamLibraryShortcut.Read(System.IO.File.ReadAllBytes(file));
                var item = renamed.Child("shortcuts").Children[1];
                long id = item.Child("appid").Number;
                item.Child("AppName").Text = "My VR Ravenfield";
                SteamLibraryShortcut.WriteForTest(file, renamed);
                SteamLibraryShortcut.ApplyToFile(file, launcher.ToLowerInvariant());
                var after = SteamLibraryShortcut.Read(System.IO.File.ReadAllBytes(file)).Child("shortcuts");
                Check(after.Children.Count == 2 && after.Children[1].Child("AppName").Text == "My VR Ravenfield" && after.Children[1].Child("appid").Number == id,
                    "Library item: renamed by the user and the path in lower case, still one item with its name and id");
                Check(SteamLibraryShortcut.RemoveFromFile(file) && System.IO.File.ReadAllBytes(file).SequenceEqual(original),
                    "Library item: the renamed one taken out, the file as it was (float, wide string and int64 values kept)");

                // Two of ours (an older install's beside this one's): one left, brought up to date, the list numbered from 0.
                SteamLibraryShortcut.ApplyToFile(file, launcher);
                var twice = SteamLibraryShortcut.Read(System.IO.File.ReadAllBytes(file));
                var items = twice.Child("shortcuts");
                var copyBytes = new System.IO.MemoryStream();
                items.Children.Add(SteamLibraryShortcut.Read(System.IO.File.ReadAllBytes(file)).Child("shortcuts").Children[1]);
                items.Children[items.Children.Count - 1].Name = "5";
                SteamLibraryShortcut.WriteForTest(file, twice);
                Check(SteamLibraryShortcut.ApplyToFile(file, launcher), "Library item: a doubled item is a change to make");
                var once = SteamLibraryShortcut.Read(System.IO.File.ReadAllBytes(file)).Child("shortcuts");
                Check(once.Children.Count == 2 && once.Children[0].Name == "0" && once.Children[1].Name == "1",
                    "Library item: two of ours made one, the list numbered from 0");
                Check(!SteamLibraryShortcut.ApplyToFile(file, launcher), "Library item: after that, nothing to change");
                SteamLibraryShortcut.RemoveFromFile(file);

                string none = System.IO.Path.Combine(dir, "new", "shortcuts.vdf");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(none));
                Check(SteamLibraryShortcut.ApplyToFile(none, launcher) && SteamLibraryShortcut.IsPresent(none), "Library item: an account with no shortcuts.vdf yet gets one");
            }
            finally
            {
                try { System.IO.Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        /// <summary>
        /// The Play-list entry in Steam's binary app cache, on a copy of the user's appinfo.vdf (never the file itself): changed and
        /// changed back, the file must load at each step, and an entry added and removed must leave it byte for byte as it was
        /// (SteamPlayEntry rewrites a record's size and its SHA-1; a slip there corrupts Steam's cache).
        /// </summary>
        private static void PlayEntryTests()
        {
            // A damaged cache (a record whose size reads 0xFFFFFFF8): refused as a bad file, in time. The walk over the records
            // stepped by that size unchecked and never ended.
            string damaged = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-test-appinfo-damaged-" + Guid.NewGuid().ToString("N") + ".vdf");
            var bytes = new List<byte>();
            bytes.AddRange(BitConverter.GetBytes(0x07564428u)); // version 28
            bytes.AddRange(BitConverter.GetBytes(1u));          // universe
            bytes.AddRange(BitConverter.GetBytes(636480u));     // an app record
            bytes.AddRange(BitConverter.GetBytes(0xFFFFFFF8u)); // its damaged size
            bytes.AddRange(new byte[80]);
            System.IO.File.WriteAllBytes(damaged, bytes.ToArray());
            string outcome = "still running after 5 s (the walk does not end)";
            var load = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    SteamPlayEntry.IsPresent(damaged);
                    outcome = "read as fine";
                }
                catch (System.IO.InvalidDataException)
                {
                    outcome = "refused";
                }
                catch (Exception e)
                {
                    outcome = e.GetType().Name;
                }
            });
            load.Wait(5000);
            Check(outcome == "refused", "Play entry: a damaged app cache is refused, not walked forever (" + outcome + ")");
            try
            {
                System.IO.File.Delete(damaged);
            }
            catch (System.IO.IOException)
            {
            }

            // An empty appinfo.vdf (a Steam that keeps its app info in appcache\appinfo\, 2026-12-22): no entry, no failure, the file left as it is.
            string empty = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-test-appinfo-empty-" + Guid.NewGuid().ToString("N") + ".vdf");
            System.IO.File.WriteAllBytes(empty, new byte[0]);
            try
            {
                var said = new List<string>();
                Check(SteamPlayEntry.Unused(empty) && SteamPlayEntry.IsPresent(empty) == null, "Play entry: an empty app cache holds no entry and is no error");
                Check(!SteamPlayEntry.Change(empty, true, said.Add) && said.Count == 1 && said[0].Contains("library"), "Play entry: adding to an empty app cache points at the library item");
                Check(!SteamPlayEntry.Change(empty, false, said.Add) && said.Count == 1, "Play entry: removing from an empty app cache is quiet");
                Check(new System.IO.FileInfo(empty).Length == 0 && !System.IO.File.Exists(empty + ".rfvr-tmp"), "Play entry: an empty app cache is left as it was");
            }
            finally
            {
                System.IO.File.Delete(empty);
            }

            string real = SteamPlayEntry.CachePath();
            if (!System.IO.File.Exists(real) || SteamPlayEntry.Unused(real))
            {
                Console.WriteLine("skip Play entry: no filled appinfo.vdf at " + real);
                return;
            }
            string copy = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rfvr-test-appinfo-" + Guid.NewGuid().ToString("N") + ".vdf");
            System.IO.File.Copy(real, copy);
            try
            {
                byte[] original = System.IO.File.ReadAllBytes(copy);
                bool? present = SteamPlayEntry.IsPresent(copy);
                if (present == null)
                {
                    Console.WriteLine("skip Play entry: the cache has no app info for Ravenfield");
                    return;
                }
                var log = new List<string>();
                bool first = SteamPlayEntry.Change(copy, !present.Value, log.Add);
                Check(first && SteamPlayEntry.IsPresent(copy) == !present.Value, "Play entry: " + (present.Value ? "removed" : "added") + " on a copy (" + string.Join(" / ", log) + ")");
                bool back = SteamPlayEntry.Change(copy, present.Value, log.Add);
                Check(back && SteamPlayEntry.IsPresent(copy) == present.Value, "Play entry: put back as it was");
                // Compared here, with the entry taken out again: below it is added once more for the "already there" check, and
                // compared after that the copy is one entry longer than the original (86 bytes: this check failed on every PC
                // whose Steam had no entry, and was skipped on the others; seen 2026-11-10).
                if (!present.Value)
                {
                    byte[] after = System.IO.File.ReadAllBytes(copy);
                    Check(SameBytes(original, after), "Play entry: the cache is byte for byte as before after add + remove (" + FirstDifference(original, after) + ")");
                }
                // Asked again with the entry there: the file does not change, and that is no failure (Setup said so on every run after the first).
                SteamPlayEntry.Change(copy, true, log.Add);
                Check(!SteamPlayEntry.Change(copy, true, log.Add) && SteamPlayEntry.Ensure(copy, log.Add), "Play entry: already there counts as there");
            }
            finally
            {
                System.IO.File.Delete(copy);
            }
        }

        /// <summary>Where two files part, for a failure line: lengths, the first differing offset and eight bytes of each from there.</summary>
        private static string FirstDifference(byte[] a, byte[] b)
        {
            int at = 0;
            while (at < a.Length && at < b.Length && a[at] == b[at])
            {
                at++;
            }
            if (at == a.Length && at == b.Length)
            {
                return "the same";
            }
            string Hex(byte[] d) => BitConverter.ToString(d, Math.Min(at, d.Length), Math.Max(0, Math.Min(8, d.Length - at)));
            return $"{a.Length} bytes before, {b.Length} after, first difference at {at}: {Hex(a)} against {Hex(b)}";
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }

        private static string Show(string s) => "'" + s.Replace("\n", "\\n") + "'";
    }
}
