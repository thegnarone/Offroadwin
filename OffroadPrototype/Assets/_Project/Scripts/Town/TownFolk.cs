using System;
using System.Collections.Generic;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.World;
using Offroad.Yard;
using UnityEngine;

namespace Offroad.Town
{
    /// <summary>
    /// The people in town, each where they work: Earl at the scrap scale, Pearl at the parts counter, Gus at the pumps,
    /// Doreen at the diner, Hollis at the hardware store, and Ray down at the creek. Walk up and press E to talk. What
    /// they say comes from how things stand (what you've sold, the job, your rods), so they remember what you did without
    /// anything extra to save. They're the same on every PC and only looks: nothing about them is sent in co-op.
    /// To add someone: a line in <see cref="Folk"/> and a case in <see cref="Say"/>.
    /// </summary>
    public class TownFolk : MonoBehaviour
    {
        public static TownFolk Instance { get; private set; }

        public class Person
        {
            public string name, job;
            public Outfits.Outfit look;
            public Vector3 at;
            public float yaw;
            /// <summary>Something they hold (Ray's rod): drawn as a thin pole from the right hand, or nothing.</summary>
            public bool rod;
            [NonSerialized] public Transform body;
            [NonSerialized] public int said = -1;
        }

        static readonly Color Skin = new Color(0.2f, 0.14f, 0.09f);

        /// <summary>Who lives in town. Positions are on the map; yaw 0 faces north.</summary>
        public static readonly Person[] Folk =
        {
            new Person { name = "Earl", job = "the scrap dealer", at = new Vector3(740.4f, 0f, 509.4f), yaw = 270f, look = new Outfits.Outfit
            {
                name = "Earl", height = 1.72f, lean = 0.9f, belly = 1f, top = new Color(0.2f, 0.32f, 0.22f), check = new Color(0.07f, 0.08f, 0.07f), topPattern = Outfits.Pattern.Check,
                bottom = new Color(0.3f, 0.26f, 0.2f), hair = Outfits.Hair.Buzzed, beard = true, hairColour = new Color(0.7f, 0.68f, 0.64f), cap = true, capColour = new Color(0.55f, 0.15f, 0.1f),
            } },
            new Person { name = "Pearl", job = "the parts counter", at = new Vector3(725.5f, 0f, 512.8f), yaw = 180f, look = new Outfits.Outfit
            {
                name = "Pearl", female = true, height = 1.62f, lean = 0.9f, belly = 0.3f, top = new Color(0.42f, 0.3f, 0.42f), bottom = new Color(0.25f, 0.27f, 0.3f), bottomPattern = Outfits.Pattern.Denim,
                hair = Outfits.Hair.Long, hairColour = new Color(0.72f, 0.7f, 0.68f),
            } },
            new Person { name = "Gus", job = "the fuel station", at = new Vector3(666.3f, 0f, 471.5f), yaw = 0f, look = new Outfits.Outfit
            {
                name = "Gus", height = 1.8f, lean = 0.75f, coveralls = true, top = new Color(0.17f, 0.24f, 0.36f), bottom = new Color(0.17f, 0.24f, 0.36f),
                hair = Outfits.Hair.Buzzed, hairColour = new Color(0.4f, 0.27f, 0.13f), cap = true, capColour = new Color(0.72f, 0.12f, 0.1f),
            } },
            new Person { name = "Doreen", job = "the diner", at = new Vector3(731.2f, 0f, 484.7f), yaw = 0f, look = new Outfits.Outfit
            {
                name = "Doreen", female = true, darkSkin = true, height = 1.65f, lean = 0.85f, belly = 0.45f, top = new Color(0.86f, 0.82f, 0.72f), bottom = new Color(0.12f, 0.42f, 0.42f),
                hair = Outfits.Hair.Buns, hairColour = new Color(0.5f, 0.48f, 0.46f),
            } },
            new Person { name = "Hollis", job = "hardware and feed", at = new Vector3(715.5f, 0.27f, 545.35f), yaw = 180f, look = new Outfits.Outfit
            {
                name = "Hollis", darkSkin = true, height = 1.88f, lean = 0.7f, top = new Color(0.3f, 0.38f, 0.48f), topPattern = Outfits.Pattern.Denim, bottom = new Color(0.36f, 0.3f, 0.22f),
                hair = Outfits.Hair.Parted, beard = true, hairColour = new Color(0.08f, 0.07f, 0.06f),
            } },
            new Person { name = "Ray", job = "fishing, in a manner of speaking", at = CreekPull.RaySpot, yaw = 165f, rod = true, look = new Outfits.Outfit
            {
                name = "Ray", height = 1.75f, lean = 0.9f, belly = 0.8f, top = new Color(0.36f, 0.38f, 0.24f), bottom = new Color(0.45f, 0.4f, 0.3f),
                hair = Outfits.Hair.Parted, beard = true, hairColour = new Color(0.5f, 0.46f, 0.42f), cap = true, capColour = new Color(0.3f, 0.34f, 0.2f),
            } },
        };

        public static Person Find(string name) => Array.Find(Folk, p => p.name == name);
        /// <summary>Where to look to talk to them.</summary>
        public static Vector3 Head(Person p) => p.body != null ? p.body.position + Vector3.up * 1.5f : p.at + Vector3.up * 1.5f;
        /// <summary>Where to point at someone by name (above their head), or null if there's nobody by that name.</summary>
        public static Vector3? Spot(string name) { var p = Find(name); return p == null ? (Vector3?)null : Head(p) + Vector3.up * 0.3f; }

        // ---- what they remember (this game only; the job itself is saved)
        static float sold;
        static int cans;

        public static void EnsureExists()
        {
            if (Instance != null) Destroy(Instance.gameObject);
            Instance = null;
            sold = 0f; cans = 0;
            CreekPull.Reset();
            if (GameObject.Find("Town") == null) return;   // a map with no town
            Instance = new GameObject("Town folk").AddComponent<TownFolk>();
            Instance.SetUp();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            LoosePart.Sold -= OnSold;
        }

        static void OnSold(LoosePart lp, float price) => sold += price;

        static string Use => InputReader.Button("E", "B", "A");
        static string Hold => InputReader.Button("left click", "RB", "R");

        void SetUp()
        {
            LoosePart.Sold -= OnSold; LoosePart.Sold += OnSold;
            foreach (var p in Folk)
            {
                var person = p;
                person.said = -1;
                var go = new GameObject(person.name + " (" + person.job + ")");
                go.transform.SetParent(transform, false);
                Vector3 at = person.at;
                float ground = ScrapPiles.HeightAt(new Vector3(at.x, 50f, at.z));
                at.y = Mathf.Max(at.y + SandboxTown.Ground, ground > 1f ? ground : SandboxTown.Ground);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, person.yaw, 0f));
                var look = PlayerLook.Build(go.transform, person.look);
                var col = go.AddComponent<CapsuleCollider>();
                col.center = Vector3.up * 0.9f; col.height = 1.8f; col.radius = 0.28f;
                if (person.rod) Rod(go.transform);
                person.body = go.transform;
                var spot = new YardSpot
                {
                    at = Head(person), reach = 2.7f,
                    text = () => $"{person.name}, {person.job}\n{Use}  talk" + Extra(person),
                    press = () => Talk(person),
                };
                if (person.name == "Hollis")
                {
                    spot.seconds = 0.5f;
                    spot.may = () => { if (Wallet.Spend(CanPrice)) return true; Notice.Show($"Hollis: \"Six dollars, friend. You've got {Wallet.Text(Wallet.Cash)}. The scrap man pays cash.\""); return false; };
                    spot.done = SellCan;
                }
                YardSpots.All.Add(spot);
            }
            YardSpots.All.Add(new YardSpot
            {
                at = SandboxTown.JobBoard, reach = 2.6f,
                text = () => $"The job board\n{Use}  read it",
                press = () => Notice.Show(CreekPull.BoardText()),
            });
            Debug.Log($"[Town] {Folk.Length} people in town");
        }

        /// <summary>A rod from the right hand out over the water, with the line hanging down.</summary>
        static void Rod(Transform t)
        {
            var mat = Surfaces.Worn("Fishing rod", new Color(0.12f, 0.1f, 0.08f), 0.4f, 0f, Surfaces.Bump.Grime, 0.2f);
            var rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(rod.GetComponent<Collider>());
            rod.name = "Rod";
            rod.transform.SetParent(t, false);
            rod.transform.localPosition = new Vector3(0.25f, 1.55f, 1.1f);
            rod.transform.localRotation = Quaternion.Euler(58f, 0f, 0f);
            rod.transform.localScale = new Vector3(0.025f, 1.3f, 0.025f);
            rod.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var line = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(line.GetComponent<Collider>());
            line.name = "Line";
            line.transform.SetParent(t, false);
            line.transform.localPosition = new Vector3(0.25f, 1.2f, 2.2f);
            line.transform.localScale = new Vector3(0.006f, 1.0f, 0.006f);
            line.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        const float CanPrice = 6f;

        static string Extra(Person p) => p.name == "Hollis" ? $"   Hold {Hold}: buy an empty jerry can ({Wallet.Text(CanPrice)})" : "";

        static void SellCan()
        {
            cans++;
            var lp = Offroad.Crafting.Crafted.Make(Offroad.Crafting.Crafted.Can, SandboxTown.HardwareShelf + new Vector3(-0.3f * (cans % 3), 0f, 0f), Quaternion.Euler(0f, 90f, 0f));
            Offroad.Crafting.Crafted.WeighCan(lp);
            Offroad.Audio.Sfx.At("clink", lp.transform.position, 0.6f, 0.9f);
            Notice.Show(cans == 1 ? $"Hollis: \"One empty can. It's by your feet. Fill it at Gus's.\"  ({Wallet.Text(Wallet.Cash)} left)"
                                  : $"Hollis: \"Another one? You're either very organised or very thirsty.\"  ({Wallet.Text(Wallet.Cash)} left)");
        }

        static void Talk(Person p)
        {
            string line = Say(p);
            if (line == null) return;
            Notice.Show($"{p.name}: \"{line}\"");
            Offroad.Audio.Sfx.At("clink", p.body.position + Vector3.up * 1.5f, 0.05f, 1.6f);
        }

        /// <summary>The next thing they say. Lines that fit how things stand come first; the rest are chat, in turn.</summary>
        static string Say(Person p)
        {
            var now = new List<string>();
            var chat = new List<string>();
            switch (p.name)
            {
                case "Earl":
                    if (sold <= 0f && !Wallet.Earned) now.Add("Leave it on the plate and I'll weigh it. Copper pays best. Dirt pays worst. I've checked.");
                    else if (sold > 0f && sold < 40f) now.Add($"That yard you bought? Old Pruitt never sold me a thing off it in thirty years. You're {Wallet.Text(sold)} ahead of him already.");
                    else if (sold >= 40f) now.Add($"{Wallet.Text(sold)} of scrap off you so far. My wife thinks I've taken up a hobby.");
                    chat.Add("Weighed a cow once. She didn't care for it either.");
                    chat.Add("If it rattles, it's worth something to somebody. Usually me.");
                    chat.Add("A part that still works pays better than its metal. A part that works and you don't need pays best.");
                    break;
                case "Pearl":
                    if (WeldRods.Rods < 5f) now.Add("Running low on rod? I can see it on you. A pack's on the counter.");
                    if (!CreekPull.Taken && !CreekPull.Paid) now.Add("Doreen's been in twice asking if anybody's got a winch. Go see her at the diner.");
                    chat.Add("Welding rods, a pack at a time. Don't weld anything you love.");
                    chat.Add("We had a parts catalogue once. Ray used it to level the pool table.");
                    chat.Add("Tack it first, drive it, then weld it. Everyone learns that the other way round once.");
                    break;
                case "Gus":
                    if (CreekPull.Taken && !CreekPull.Out) now.Add("Ray came by for bait this morning and went straight down to the creek. In the wagon. Should've known.");
                    chat.Add("Pumps work. Bring your own can, ours walked off.");
                    chat.Add("Run dry out there and you walk back. Everybody does it once. Some folks twice.");
                    chat.Add("Hollis sells empty cans up the back lane. Six bucks. I sell what goes in them.");
                    break;
                case "Doreen":
                    return CreekPull.TalkToDoreen();
                case "Ray":
                    return CreekPull.TalkToRay();
                case "Hollis":
                    if (cans > 0) now.Add("Fill those cans at Gus's, not the creek. Somebody has to say it.");
                    chat.Add("Feed's for the goats out back. There are no goats. Long story.");
                    chat.Add("Empty jerry cans, six dollars. Full of nothing, which is the cheapest thing I sell.");
                    chat.Add("Those lots along the lane are for sale. Town grows when somebody needs something. That's how I got here.");
                    break;
            }
            if (now.Count > 0 && (p.said < 0 || p.said % 2 == 0)) { p.said++; return now[(p.said / 2) % now.Count]; }
            p.said++;
            return chat.Count > 0 ? chat[p.said % chat.Count] : null;
        }

        void Update()
        {
            // Turn to face you when you come close, and back to work when you go.
            var sw = VehicleSwitcher.Instance;
            if (sw == null || sw.player == null) return;
            Vector3 me = sw.player.transform.position;
            float k = 1f - Mathf.Exp(-4f * Time.deltaTime);
            foreach (var p in Folk)
            {
                if (p.body == null) continue;
                Vector3 to = me - p.body.position; to.y = 0f;
                float yaw = p.yaw;
                if (sw.OnFoot && to.sqrMagnitude < 25f && to.sqrMagnitude > 0.04f && !p.rod) yaw = Quaternion.LookRotation(to).eulerAngles.y;
                p.body.rotation = Quaternion.Slerp(p.body.rotation, Quaternion.Euler(0f, yaw, 0f), k);
            }
        }
    }
}
