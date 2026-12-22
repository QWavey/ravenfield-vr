using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// One cartridge as it is drawn, thrown out and held: its case along +Z from the head, its bullet, what the empty case and the
    /// whole round weigh. Lengths in metres (given in millimetres, as the drawings of the standards give them), weights in kg.
    /// </summary>
    internal readonly struct Cartridge
    {
        public readonly string Name;
        /// <summary>Radii: the rim, the body over the head, the body under the shoulder, the neck, the bullet.</summary>
        public readonly float Rim, Body, Shoulder, Neck, Bullet;
        /// <summary>From the head: where the shoulder begins, where the neck begins, the case's mouth, the bullet's tip.</summary>
        public readonly float ShoulderAt, NeckAt, Case, Overall;
        public readonly float CaseMass, RoundMass;
        /// <summary>Lacquered steel, not brass (most Russian and Chinese service rounds).</summary>
        public readonly bool Steel;
        /// <summary>A flat or round nose (a pistol's), not a pointed one.</summary>
        public readonly bool Blunt;

        /// <summary>A straight case.</summary>
        public Cartridge(string name, float rim, float body, float length, float bullet, float overall, float caseGrams, float roundGrams, bool steel = false)
            : this(name, rim, body, body * 0.985f, body * 0.98f, length * 0.6f, length * 0.62f, length, bullet, overall, caseGrams, roundGrams, steel, true)
        {
        }

        /// <summary>A bottlenecked case.</summary>
        public Cartridge(string name, float rim, float body, float shoulder, float neck, float shoulderAt, float neckAt, float length, float bullet, float overall,
            float caseGrams, float roundGrams, bool steel = false, bool blunt = false)
        {
            const float mm = 0.001f, half = 0.0005f;
            Name = name;
            Rim = rim * half;
            Body = body * half;
            Shoulder = shoulder * half;
            Neck = neck * half;
            Bullet = bullet * half;
            ShoulderAt = shoulderAt * mm;
            NeckAt = neckAt * mm;
            Case = length * mm;
            Overall = overall * mm;
            CaseMass = caseGrams * mm;
            RoundMass = roundGrams * mm;
            Steel = steel;
            Blunt = blunt;
        }

        /// <summary>The case's outline from its head: a rim, the groove before it, the body, the shoulder, the neck (z and radius, a lathe's rings).</summary>
        public void Outline(out float[] z, out float[] r)
        {
            // (The extractor groove: a rim no wider than the body stands out by it. A rimmed case has none.)
            float rimDepth = Mathf.Min(0.0014f, Case * 0.06f), groove = Rim > Body * 1.04f ? Body : Body * 0.87f;
            z = new[] { 0f, 0f, rimDepth, rimDepth * 1.15f, rimDepth * 1.9f, rimDepth * 2.6f, ShoulderAt, NeckAt, Case };
            r = new[] { 0f, Rim, Rim, groove, groove, Body, Shoulder, Neck, Neck };
        }

        /// <summary>The bullet's outline on from the case's mouth: a pointed one tapers from a third of its way, a blunt one rounds off at its end.</summary>
        public void BulletOutline(out float[] z, out float[] r)
        {
            float l = Overall - Case;
            z = Blunt ? new[] { Case, Case + l * 0.45f, Case + l * 0.8f, Overall, Overall } : new[] { Case, Case + l * 0.3f, Case + l * 0.7f, Overall, Overall };
            r = Blunt ? new[] { Bullet, Bullet, Bullet * 0.72f, Bullet * 0.35f, 0f } : new[] { Bullet, Bullet, Bullet * 0.66f, Bullet * 0.12f, 0f };
        }

        /// <summary>
        /// How far a pistol's slide goes back for it: the round's length to throw it out and pick up the next, and about two thirds of it again
        /// (9 mm: 48 mm, .45: 53 mm, as the service pistols of those calibres).
        /// </summary>
        public float PistolStroke => Overall * 1.63f;

        /// <summary>
        /// The pitch its empty case rings at, against the game's case sound (a rifle's 45 mm case): a short light one higher, a machine
        /// gun's half-inch one lower.
        /// </summary>
        public float Ring => Mathf.Clamp(Mathf.Pow(0.045f / Mathf.Max(0.01f, Case), 0.3f), 0.72f, 1.3f) * (Steel ? 0.95f : 1f);
    }

    /// <summary>
    /// The cartridges of the guns the game and its workshop have (2026-12-22): every gun threw one of four cases before, a .45 pistol and
    /// a 9 mm submachine gun a 5.56 rifle's or a 9 mm pistol's. Which a gun fires stands in GunPhysicsTable.cs by name.
    /// </summary>
    internal static class Cartridges
    {
        internal static readonly Cartridge[] All =
        {
            // Pistols and revolvers.
            new Cartridge("9x19", 9.96f, 9.93f, 19.15f, 9.03f, 29.7f, 3.9f, 12f),
            new Cartridge(".45 ACP", 12.19f, 12.09f, 22.8f, 11.48f, 32.4f, 5.6f, 21f),
            new Cartridge(".40 S&W", 10.77f, 10.77f, 21.6f, 10.17f, 28.8f, 4.4f, 16f),
            new Cartridge("10mm", 10.8f, 10.8f, 25.2f, 10.17f, 32f, 4.9f, 18f),
            new Cartridge("9x18", 9.95f, 9.95f, 18.1f, 9.27f, 25f, 3.4f, 10f, steel: true),
            new Cartridge(".380 ACP", 9.5f, 9.5f, 17.3f, 9.03f, 25f, 3.1f, 9.5f),
            new Cartridge(".32 ACP", 9.1f, 8.55f, 17.2f, 7.94f, 25f, 2.5f, 7.7f),
            new Cartridge(".22 LR", 7.1f, 5.74f, 15.6f, 5.66f, 25.4f, 0.65f, 3.4f),
            new Cartridge(".357 Magnum", 11.18f, 9.63f, 33f, 9.07f, 40f, 5f, 16f),
            new Cartridge(".38 Special", 11.18f, 9.63f, 29.3f, 9.07f, 39f, 4.3f, 15f),
            new Cartridge(".44 Magnum", 13.06f, 11.61f, 32.6f, 10.97f, 40.9f, 7.4f, 24f),
            new Cartridge(".45 Colt", 13f, 12.19f, 32.6f, 11.48f, 40.6f, 7f, 24f),
            new Cartridge(".50 AE", 13.06f, 13.87f, 32.6f, 12.7f, 40.9f, 9.5f, 31f),
            new Cartridge(".500 Magnum", 14.2f, 13.5f, 41.3f, 12.7f, 53f, 12f, 38f),
            new Cartridge("7.62x25", 9.98f, 9.83f, 9.48f, 8.48f, 18.7f, 20.4f, 25.1f, 7.85f, 35f, 4.8f, 10.7f, steel: true, blunt: true),
            // Small rifle rounds of submachine guns.
            new Cartridge("5.7x28", 7.8f, 7.95f, 7.9f, 6.38f, 22.7f, 24.2f, 28.9f, 5.7f, 40.5f, 2.9f, 6f),
            new Cartridge("4.6x30", 8.02f, 8.02f, 7.75f, 5.31f, 23.4f, 25.5f, 30.5f, 4.65f, 38.5f, 3f, 6.5f),
            // Rifles and machine guns.
            new Cartridge("5.56x45", 9.6f, 9.58f, 9f, 6.43f, 36.5f, 39.6f, 44.7f, 5.7f, 57.4f, 6.1f, 12f),
            new Cartridge("5.45x39", 10f, 10f, 9.25f, 6.29f, 30.8f, 34.2f, 39.8f, 5.6f, 57f, 5.4f, 10.6f, steel: true),
            new Cartridge("5.8x42", 10.42f, 10.4f, 9.6f, 6.75f, 32.4f, 35.8f, 42.2f, 6f, 58f, 6.7f, 12.8f, steel: true),
            new Cartridge("7.62x39", 11.35f, 11.35f, 10.07f, 8.6f, 30.5f, 33f, 38.7f, 7.92f, 56f, 6.8f, 16.3f, steel: true),
            new Cartridge("9x39", 11.35f, 11.35f, 10.4f, 10f, 30.6f, 31.4f, 38.8f, 9.26f, 56f, 6.6f, 23f, steel: true),
            new Cartridge(".300 BLK", 9.6f, 9.55f, 9.17f, 8.48f, 27.6f, 29.2f, 34.7f, 7.82f, 57f, 4.9f, 13.5f),
            new Cartridge("7.62x51", 12.01f, 11.94f, 11.53f, 8.77f, 39.6f, 43.5f, 51.2f, 7.82f, 71.1f, 11.6f, 24.5f),
            new Cartridge("7.62x54R", 14.48f, 12.37f, 11.61f, 8.53f, 39f, 43.6f, 53.7f, 7.92f, 77.2f, 9.8f, 22.5f, steel: true),
            new Cartridge("7.92x57", 11.95f, 11.94f, 10.95f, 9.08f, 46.1f, 48.4f, 57f, 8.22f, 82f, 11.8f, 26.5f),
            new Cartridge(".30-06", 12.01f, 11.96f, 11.2f, 8.63f, 49.5f, 53.6f, 63.3f, 7.82f, 84.8f, 12.6f, 26f),
            new Cartridge("6.5x49", 12.01f, 11.95f, 11.73f, 7.49f, 37.9f, 41.7f, 48.8f, 6.71f, 71.8f, 10.6f, 23f),
            new Cartridge("6.8x51", 12.01f, 11.94f, 11.68f, 7.9f, 40f, 43.5f, 51.2f, 7.06f, 71f, 10.8f, 23f),
            new Cartridge(".300 Win Mag", 13.51f, 13.03f, 12.42f, 8.61f, 55.9f, 59.7f, 66.5f, 7.82f, 84.8f, 15.6f, 32f),
            new Cartridge(".338 Lapua", 14.93f, 14.91f, 13.82f, 9.46f, 54.5f, 61f, 69.2f, 8.61f, 93.5f, 21f, 44f),
            new Cartridge(".50 BMG", 20.42f, 20.42f, 18.14f, 14.22f, 76.3f, 83.8f, 99.3f, 13f, 138f, 55f, 117f),
            new Cartridge("12.7x108", 21.75f, 21.75f, 18.9f, 13.9f, 83.5f, 90f, 107f, 13f, 147f, 62f, 134f),
        };

        /// <summary>The cartridge's place in <see cref="All"/> by its name; -1 for none (a shell, a rocket, one not listed).</summary>
        internal static int IndexOf(string name)
        {
            if (!string.IsNullOrEmpty(name))
            {
                for (int i = 0; i < All.Length; i++)
                {
                    if (All[i].Name == name)
                    {
                        return i;
                    }
                }
            }
            return -1;
        }
    }
}
