using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Net
{
    /// <summary>
    /// A game's picture code (#1165): <see cref="Length"/> pictures drawn
    /// from a set of <see cref="SetSize"/>, the game's password in a form
    /// players can read aloud and click. The host's game draws it with the
    /// system's cryptographic generator; nobody makes one up. It travels as a
    /// password does (SPAKE2 in LockstepSession.Admission), keyed on its
    /// canonical form, <see cref="ToPassword"/>: nothing on the wire changes.
    /// <para>
    /// 6 from 256 is 48 bits (#1164): with SPAKE2 (<see cref="Spake2"/>)
    /// nobody can guess a code offline, only one try per connection, and the
    /// per-address limits count those, so 48 bits are far beyond reach. The
    /// length and the set's size are these two constants only.
    /// </para>
    /// <para>
    /// The pictures are Noto Emoji images (Apache 2.0) the game ships as one
    /// atlas, <see cref="AtlasFile"/>, in this table's order, 16 to a row,
    /// built by Tools/sessioncode/build_pictures.py from this table. Each has
    /// a short English name, translated, so a code can be read aloud; a code
    /// pasted as text (the names, in any language shown, any case and
    /// spacing, or the emoji) reads back (<see cref="TryParse"/>). The order
    /// is the code: never reorder or replace an entry without a new game
    /// version. Unity-free.
    /// </para>
    /// </summary>
    public static class SessionCode
    {
        /// <summary>Pictures in a code.</summary>
        public const int Length = 6;

        /// <summary>Pictures in the set; at most 256 (a code's index is drawn from a byte).</summary>
        public const int SetSize = 256;

        /// <summary>The context the pictures' names are translated in.</summary>
        public const string NameContext = "session code picture";

        /// <summary>The canonical form's start: <c>pictures:</c> and the indices in hex, two digits each.</summary>
        public const string PasswordPrefix = "pictures:";

        /// <summary>The atlas, under StreamingAssets: 16 pictures a row, each <see cref="AtlasCell"/> pixels, in table order from the top left.</summary>
        public const string AtlasFile = "SessionCode/pictures.png";

        /// <summary>Pixels of one picture in the atlas.</summary>
        public const int AtlasCell = 64;

        /// <summary>Pictures in a row of the atlas.</summary>
        public const int AtlasColumns = 16;

        /// <summary>Text longer than this is not read as a code (it bounds the work of reading one).</summary>
        public const int MaxTextChars = 1024;

        /// <summary>One picture: its English name (translated with <see cref="NameContext"/> when shown) and its emoji.</summary>
        public readonly struct Picture
        {
            public readonly string Name;
            public readonly int CodePoint;

            public Picture(string name, int codePoint)
            {
                Name = name;
                CodePoint = codePoint;
            }

            /// <summary>The emoji, as text (without a variation selector).</summary>
            public string Emoji => char.ConvertFromUtf32(CodePoint);
        }

        /// <summary>The set, in code order.</summary>
        public static IReadOnlyList<Picture> Pictures => s_Pictures;

        /// <summary>A picture's name in the shown language (<see cref="NameContext"/>).</summary>
        public static string ShownName(string english) => Translations.TC(NameContext, english);

        /// <summary>The bits of a drawn code: <see cref="Length"/> times log2 of <see cref="SetSize"/>.</summary>
        public static double Bits => Length * Math.Log(SetSize, 2);

        static readonly Picture[] s_Pictures =
        {
            new Picture(Translations.Mark(NameContext, "dog"), 0x1F415),
            new Picture(Translations.Mark(NameContext, "cat"), 0x1F408),
            new Picture(Translations.Mark(NameContext, "mouse"), 0x1F401),
            new Picture(Translations.Mark(NameContext, "rabbit"), 0x1F407),
            new Picture(Translations.Mark(NameContext, "fox"), 0x1F98A),
            new Picture(Translations.Mark(NameContext, "bear"), 0x1F43B),
            new Picture(Translations.Mark(NameContext, "panda"), 0x1F43C),
            new Picture(Translations.Mark(NameContext, "koala"), 0x1F428),
            new Picture(Translations.Mark(NameContext, "tiger"), 0x1F405),
            new Picture(Translations.Mark(NameContext, "lion"), 0x1F981),
            new Picture(Translations.Mark(NameContext, "cow"), 0x1F404),
            new Picture(Translations.Mark(NameContext, "pig"), 0x1F416),
            new Picture(Translations.Mark(NameContext, "frog"), 0x1F438),
            new Picture(Translations.Mark(NameContext, "monkey"), 0x1F412),
            new Picture(Translations.Mark(NameContext, "chicken"), 0x1F414),
            new Picture(Translations.Mark(NameContext, "penguin"), 0x1F427),
            new Picture(Translations.Mark(NameContext, "duck"), 0x1F986),
            new Picture(Translations.Mark(NameContext, "eagle"), 0x1F985),
            new Picture(Translations.Mark(NameContext, "owl"), 0x1F989),
            new Picture(Translations.Mark(NameContext, "bat"), 0x1F987),
            new Picture(Translations.Mark(NameContext, "wolf"), 0x1F43A),
            new Picture(Translations.Mark(NameContext, "horse"), 0x1F40E),
            new Picture(Translations.Mark(NameContext, "unicorn"), 0x1F984),
            new Picture(Translations.Mark(NameContext, "bee"), 0x1F41D),
            new Picture(Translations.Mark(NameContext, "snail"), 0x1F40C),
            new Picture(Translations.Mark(NameContext, "butterfly"), 0x1F98B),
            new Picture(Translations.Mark(NameContext, "ladybird"), 0x1F41E),
            new Picture(Translations.Mark(NameContext, "ant"), 0x1F41C),
            new Picture(Translations.Mark(NameContext, "spider"), 0x1F577),
            new Picture(Translations.Mark(NameContext, "scorpion"), 0x1F982),
            new Picture(Translations.Mark(NameContext, "turtle"), 0x1F422),
            new Picture(Translations.Mark(NameContext, "snake"), 0x1F40D),
            new Picture(Translations.Mark(NameContext, "lizard"), 0x1F98E),
            new Picture(Translations.Mark(NameContext, "dinosaur"), 0x1F996),
            new Picture(Translations.Mark(NameContext, "octopus"), 0x1F419),
            new Picture(Translations.Mark(NameContext, "crab"), 0x1F980),
            new Picture(Translations.Mark(NameContext, "whale"), 0x1F40B),
            new Picture(Translations.Mark(NameContext, "dolphin"), 0x1F42C),
            new Picture(Translations.Mark(NameContext, "shark"), 0x1F988),
            new Picture(Translations.Mark(NameContext, "fish"), 0x1F41F),
            new Picture(Translations.Mark(NameContext, "pufferfish"), 0x1F421),
            new Picture(Translations.Mark(NameContext, "camel"), 0x1F42B),
            new Picture(Translations.Mark(NameContext, "elephant"), 0x1F418),
            new Picture(Translations.Mark(NameContext, "giraffe"), 0x1F992),
            new Picture(Translations.Mark(NameContext, "zebra"), 0x1F993),
            new Picture(Translations.Mark(NameContext, "rhino"), 0x1F98F),
            new Picture(Translations.Mark(NameContext, "hippo"), 0x1F99B),
            new Picture(Translations.Mark(NameContext, "kangaroo"), 0x1F998),
            new Picture(Translations.Mark(NameContext, "hedgehog"), 0x1F994),
            new Picture(Translations.Mark(NameContext, "sloth"), 0x1F9A5),
            new Picture(Translations.Mark(NameContext, "otter"), 0x1F9A6),
            new Picture(Translations.Mark(NameContext, "skunk"), 0x1F9A8),
            new Picture(Translations.Mark(NameContext, "flamingo"), 0x1F9A9),
            new Picture(Translations.Mark(NameContext, "peacock"), 0x1F99A),
            new Picture(Translations.Mark(NameContext, "parrot"), 0x1F99C),
            new Picture(Translations.Mark(NameContext, "crocodile"), 0x1F40A),
            new Picture(Translations.Mark(NameContext, "goat"), 0x1F410),
            new Picture(Translations.Mark(NameContext, "sheep"), 0x1F411),
            new Picture(Translations.Mark(NameContext, "deer"), 0x1F98C),
            new Picture(Translations.Mark(NameContext, "seal"), 0x1F9AD),
            new Picture(Translations.Mark(NameContext, "worm"), 0x1FAB1),
            new Picture(Translations.Mark(NameContext, "jellyfish"), 0x1FABC),
            new Picture(Translations.Mark(NameContext, "microbe"), 0x1F9A0),
            new Picture(Translations.Mark(NameContext, "cactus"), 0x1F335),
            new Picture(Translations.Mark(NameContext, "palm"), 0x1F334),
            new Picture(Translations.Mark(NameContext, "tree"), 0x1F333),
            new Picture(Translations.Mark(NameContext, "sunflower"), 0x1F33B),
            new Picture(Translations.Mark(NameContext, "tulip"), 0x1F337),
            new Picture(Translations.Mark(NameContext, "rose"), 0x1F339),
            new Picture(Translations.Mark(NameContext, "mushroom"), 0x1F344),
            new Picture(Translations.Mark(NameContext, "clover"), 0x1F340),
            new Picture(Translations.Mark(NameContext, "sun"), 0x2600),
            new Picture(Translations.Mark(NameContext, "star"), 0x2B50),
            new Picture(Translations.Mark(NameContext, "cloud"), 0x2601),
            new Picture(Translations.Mark(NameContext, "snowflake"), 0x2744),
            new Picture(Translations.Mark(NameContext, "lightning"), 0x26A1),
            new Picture(Translations.Mark(NameContext, "fire"), 0x1F525),
            new Picture(Translations.Mark(NameContext, "drop"), 0x1F4A7),
            new Picture(Translations.Mark(NameContext, "wave"), 0x1F30A),
            new Picture(Translations.Mark(NameContext, "volcano"), 0x1F30B),
            new Picture(Translations.Mark(NameContext, "mountain"), 0x26F0),
            new Picture(Translations.Mark(NameContext, "umbrella"), 0x2602),
            new Picture(Translations.Mark(NameContext, "comet"), 0x2604),
            new Picture(Translations.Mark(NameContext, "tornado"), 0x1F32A),
            new Picture(Translations.Mark(NameContext, "snowman"), 0x26C4),
            new Picture(Translations.Mark(NameContext, "planet"), 0x1FA90),
            new Picture(Translations.Mark(NameContext, "rock"), 0x1FAA8),
            new Picture(Translations.Mark(NameContext, "log"), 0x1FAB5),
            new Picture(Translations.Mark(NameContext, "feather"), 0x1FAB6),
            new Picture(Translations.Mark(NameContext, "shell"), 0x1F41A),
            new Picture(Translations.Mark(NameContext, "coral"), 0x1FAB8),
            new Picture(Translations.Mark(NameContext, "apple"), 0x1F34E),
            new Picture(Translations.Mark(NameContext, "pear"), 0x1F350),
            new Picture(Translations.Mark(NameContext, "banana"), 0x1F34C),
            new Picture(Translations.Mark(NameContext, "grapes"), 0x1F347),
            new Picture(Translations.Mark(NameContext, "lemon"), 0x1F34B),
            new Picture(Translations.Mark(NameContext, "orange"), 0x1F34A),
            new Picture(Translations.Mark(NameContext, "watermelon"), 0x1F349),
            new Picture(Translations.Mark(NameContext, "strawberry"), 0x1F353),
            new Picture(Translations.Mark(NameContext, "cherries"), 0x1F352),
            new Picture(Translations.Mark(NameContext, "pineapple"), 0x1F34D),
            new Picture(Translations.Mark(NameContext, "coconut"), 0x1F965),
            new Picture(Translations.Mark(NameContext, "kiwi"), 0x1F95D),
            new Picture(Translations.Mark(NameContext, "avocado"), 0x1F951),
            new Picture(Translations.Mark(NameContext, "tomato"), 0x1F345),
            new Picture(Translations.Mark(NameContext, "carrot"), 0x1F955),
            new Picture(Translations.Mark(NameContext, "corn"), 0x1F33D),
            new Picture(Translations.Mark(NameContext, "chilli"), 0x1F336),
            new Picture(Translations.Mark(NameContext, "cucumber"), 0x1F952),
            new Picture(Translations.Mark(NameContext, "broccoli"), 0x1F966),
            new Picture(Translations.Mark(NameContext, "onion"), 0x1F9C5),
            new Picture(Translations.Mark(NameContext, "potato"), 0x1F954),
            new Picture(Translations.Mark(NameContext, "peanut"), 0x1F95C),
            new Picture(Translations.Mark(NameContext, "bread"), 0x1F35E),
            new Picture(Translations.Mark(NameContext, "croissant"), 0x1F950),
            new Picture(Translations.Mark(NameContext, "pretzel"), 0x1F968),
            new Picture(Translations.Mark(NameContext, "pancakes"), 0x1F95E),
            new Picture(Translations.Mark(NameContext, "cheese"), 0x1F9C0),
            new Picture(Translations.Mark(NameContext, "egg"), 0x1F95A),
            new Picture(Translations.Mark(NameContext, "burger"), 0x1F354),
            new Picture(Translations.Mark(NameContext, "fries"), 0x1F35F),
            new Picture(Translations.Mark(NameContext, "pizza"), 0x1F355),
            new Picture(Translations.Mark(NameContext, "sandwich"), 0x1F96A),
            new Picture(Translations.Mark(NameContext, "popcorn"), 0x1F37F),
            new Picture(Translations.Mark(NameContext, "doughnut"), 0x1F369),
            new Picture(Translations.Mark(NameContext, "cookie"), 0x1F36A),
            new Picture(Translations.Mark(NameContext, "cake"), 0x1F382),
            new Picture(Translations.Mark(NameContext, "pie"), 0x1F967),
            new Picture(Translations.Mark(NameContext, "chocolate"), 0x1F36B),
            new Picture(Translations.Mark(NameContext, "lollipop"), 0x1F36D),
            new Picture(Translations.Mark(NameContext, "honey"), 0x1F36F),
            new Picture(Translations.Mark(NameContext, "milk"), 0x1F95B),
            new Picture(Translations.Mark(NameContext, "coffee"), 0x2615),
            new Picture(Translations.Mark(NameContext, "teapot"), 0x1FAD6),
            new Picture(Translations.Mark(NameContext, "car"), 0x1F697),
            new Picture(Translations.Mark(NameContext, "bus"), 0x1F68C),
            new Picture(Translations.Mark(NameContext, "locomotive"), 0x1F682),
            new Picture(Translations.Mark(NameContext, "bicycle"), 0x1F6B2),
            new Picture(Translations.Mark(NameContext, "scooter"), 0x1F6F4),
            new Picture(Translations.Mark(NameContext, "motorbike"), 0x1F3CD),
            new Picture(Translations.Mark(NameContext, "tractor"), 0x1F69C),
            new Picture(Translations.Mark(NameContext, "truck"), 0x1F69A),
            new Picture(Translations.Mark(NameContext, "ambulance"), 0x1F691),
            new Picture(Translations.Mark(NameContext, "plane"), 0x2708),
            new Picture(Translations.Mark(NameContext, "helicopter"), 0x1F681),
            new Picture(Translations.Mark(NameContext, "rocket"), 0x1F680),
            new Picture(Translations.Mark(NameContext, "ship"), 0x1F6A2),
            new Picture(Translations.Mark(NameContext, "sailboat"), 0x26F5),
            new Picture(Translations.Mark(NameContext, "canoe"), 0x1F6F6),
            new Picture(Translations.Mark(NameContext, "anchor"), 0x2693),
            new Picture(Translations.Mark(NameContext, "skateboard"), 0x1F6F9),
            new Picture(Translations.Mark(NameContext, "parachute"), 0x1FA82),
            new Picture(Translations.Mark(NameContext, "balloon"), 0x1F388),
            new Picture(Translations.Mark(NameContext, "kite"), 0x1FA81),
            new Picture(Translations.Mark(NameContext, "ufo"), 0x1F6F8),
            new Picture(Translations.Mark(NameContext, "hammer"), 0x1F528),
            new Picture(Translations.Mark(NameContext, "wrench"), 0x1F527),
            new Picture(Translations.Mark(NameContext, "screwdriver"), 0x1FA9B),
            new Picture(Translations.Mark(NameContext, "saw"), 0x1FA9A),
            new Picture(Translations.Mark(NameContext, "axe"), 0x1FA93),
            new Picture(Translations.Mark(NameContext, "ladder"), 0x1FA9C),
            new Picture(Translations.Mark(NameContext, "magnet"), 0x1F9F2),
            new Picture(Translations.Mark(NameContext, "scissors"), 0x2702),
            new Picture(Translations.Mark(NameContext, "ruler"), 0x1F4CF),
            new Picture(Translations.Mark(NameContext, "pencil"), 0x270F),
            new Picture(Translations.Mark(NameContext, "brush"), 0x1F58C),
            new Picture(Translations.Mark(NameContext, "key"), 0x1F511),
            new Picture(Translations.Mark(NameContext, "lock"), 0x1F512),
            new Picture(Translations.Mark(NameContext, "bell"), 0x1F514),
            new Picture(Translations.Mark(NameContext, "bulb"), 0x1F4A1),
            new Picture(Translations.Mark(NameContext, "candle"), 0x1F56F),
            new Picture(Translations.Mark(NameContext, "torch"), 0x1F526),
            new Picture(Translations.Mark(NameContext, "battery"), 0x1F50B),
            new Picture(Translations.Mark(NameContext, "plug"), 0x1F50C),
            new Picture(Translations.Mark(NameContext, "magnifier"), 0x1F50D),
            new Picture(Translations.Mark(NameContext, "telescope"), 0x1F52D),
            new Picture(Translations.Mark(NameContext, "microscope"), 0x1F52C),
            new Picture(Translations.Mark(NameContext, "compass"), 0x1F9ED),
            new Picture(Translations.Mark(NameContext, "clock"), 0x23F0),
            new Picture(Translations.Mark(NameContext, "hourglass"), 0x231B),
            new Picture(Translations.Mark(NameContext, "thermometer"), 0x1F321),
            new Picture(Translations.Mark(NameContext, "glasses"), 0x1F453),
            new Picture(Translations.Mark(NameContext, "hat"), 0x1F3A9),
            new Picture(Translations.Mark(NameContext, "crown"), 0x1F451),
            new Picture(Translations.Mark(NameContext, "gem"), 0x1F48E),
            new Picture(Translations.Mark(NameContext, "shoe"), 0x1F45F),
            new Picture(Translations.Mark(NameContext, "sock"), 0x1F9E6),
            new Picture(Translations.Mark(NameContext, "shirt"), 0x1F455),
            new Picture(Translations.Mark(NameContext, "dress"), 0x1F457),
            new Picture(Translations.Mark(NameContext, "jeans"), 0x1F456),
            new Picture(Translations.Mark(NameContext, "backpack"), 0x1F392),
            new Picture(Translations.Mark(NameContext, "briefcase"), 0x1F4BC),
            new Picture(Translations.Mark(NameContext, "gift"), 0x1F381),
            new Picture(Translations.Mark(NameContext, "trophy"), 0x1F3C6),
            new Picture(Translations.Mark(NameContext, "medal"), 0x1F3C5),
            new Picture(Translations.Mark(NameContext, "dice"), 0x1F3B2),
            new Picture(Translations.Mark(NameContext, "puzzle"), 0x1F9E9),
            new Picture(Translations.Mark(NameContext, "teddy"), 0x1F9F8),
            new Picture(Translations.Mark(NameContext, "football"), 0x26BD),
            new Picture(Translations.Mark(NameContext, "basketball"), 0x1F3C0),
            new Picture(Translations.Mark(NameContext, "tennis"), 0x1F3BE),
            new Picture(Translations.Mark(NameContext, "target"), 0x1F3AF),
            new Picture(Translations.Mark(NameContext, "guitar"), 0x1F3B8),
            new Picture(Translations.Mark(NameContext, "trumpet"), 0x1F3BA),
            new Picture(Translations.Mark(NameContext, "drum"), 0x1F941),
            new Picture(Translations.Mark(NameContext, "piano"), 0x1F3B9),
            new Picture(Translations.Mark(NameContext, "microphone"), 0x1F3A4),
            new Picture(Translations.Mark(NameContext, "headphones"), 0x1F3A7),
            new Picture(Translations.Mark(NameContext, "radio"), 0x1F4FB),
            new Picture(Translations.Mark(NameContext, "television"), 0x1F4FA),
            new Picture(Translations.Mark(NameContext, "camera"), 0x1F4F7),
            new Picture(Translations.Mark(NameContext, "projector"), 0x1F4FD),
            new Picture(Translations.Mark(NameContext, "mobile"), 0x1F4F1),
            new Picture(Translations.Mark(NameContext, "telephone"), 0x260E),
            new Picture(Translations.Mark(NameContext, "laptop"), 0x1F4BB),
            new Picture(Translations.Mark(NameContext, "keyboard"), 0x2328),
            new Picture(Translations.Mark(NameContext, "gamepad"), 0x1F3AE),
            new Picture(Translations.Mark(NameContext, "robot"), 0x1F916),
            new Picture(Translations.Mark(NameContext, "book"), 0x1F4D5),
            new Picture(Translations.Mark(NameContext, "newspaper"), 0x1F4F0),
            new Picture(Translations.Mark(NameContext, "envelope"), 0x2709),
            new Picture(Translations.Mark(NameContext, "mailbox"), 0x1F4EB),
            new Picture(Translations.Mark(NameContext, "glove"), 0x1F9E4),
            new Picture(Translations.Mark(NameContext, "paperclip"), 0x1F4CE),
            new Picture(Translations.Mark(NameContext, "pin"), 0x1F4CC),
            new Picture(Translations.Mark(NameContext, "basket"), 0x1F9FA),
            new Picture(Translations.Mark(NameContext, "bucket"), 0x1FAA3),
            new Picture(Translations.Mark(NameContext, "broom"), 0x1F9F9),
            new Picture(Translations.Mark(NameContext, "soap"), 0x1F9FC),
            new Picture(Translations.Mark(NameContext, "toothbrush"), 0x1FAA5),
            new Picture(Translations.Mark(NameContext, "bath"), 0x1F6C1),
            new Picture(Translations.Mark(NameContext, "bed"), 0x1F6CF),
            new Picture(Translations.Mark(NameContext, "chair"), 0x1FA91),
            new Picture(Translations.Mark(NameContext, "door"), 0x1F6AA),
            new Picture(Translations.Mark(NameContext, "window"), 0x1FA9F),
            new Picture(Translations.Mark(NameContext, "sofa"), 0x1F6CB),
            new Picture(Translations.Mark(NameContext, "house"), 0x1F3E0),
            new Picture(Translations.Mark(NameContext, "castle"), 0x1F3F0),
            new Picture(Translations.Mark(NameContext, "tent"), 0x26FA),
            new Picture(Translations.Mark(NameContext, "factory"), 0x1F3ED),
            new Picture(Translations.Mark(NameContext, "fountain"), 0x26F2),
            new Picture(Translations.Mark(NameContext, "carousel"), 0x1F3A0),
            new Picture(Translations.Mark(NameContext, "stadium"), 0x1F3DF),
            new Picture(Translations.Mark(NameContext, "chain"), 0x26D3),
            new Picture(Translations.Mark(NameContext, "gear"), 0x2699),
            new Picture(Translations.Mark(NameContext, "bolt"), 0x1F529),
            new Picture(Translations.Mark(NameContext, "toolbox"), 0x1F9F0),
            new Picture(Translations.Mark(NameContext, "yarn"), 0x1F9F6),
            new Picture(Translations.Mark(NameContext, "abacus"), 0x1F9EE),
            new Picture(Translations.Mark(NameContext, "scales"), 0x2696),
            new Picture(Translations.Mark(NameContext, "stethoscope"), 0x1FA7A),
            new Picture(Translations.Mark(NameContext, "coin"), 0x1FA99),
            new Picture(Translations.Mark(NameContext, "wand"), 0x1FA84),
            new Picture(Translations.Mark(NameContext, "brick"), 0x1F9F1),
            new Picture(Translations.Mark(NameContext, "cutlery"), 0x1F374),
            new Picture(Translations.Mark(NameContext, "heart"), 0x2764),
        };

        static Dictionary<int, int> s_ByCodePoint;

        static Dictionary<int, int> ByCodePoint()
        {
            if (s_ByCodePoint == null)
            {
                var d = new Dictionary<int, int>(s_Pictures.Length);
                for (int i = 0; i < s_Pictures.Length; i++)
                {
                    d[s_Pictures[i].CodePoint] = i;
                }

                s_ByCodePoint = d;
            }

            return s_ByCodePoint;
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>A new code, drawn with the system's cryptographic generator.</summary>
        public static int[] Draw()
        {
            using (var rng = RandomNumberGenerator.Create())
            {
                return Draw(rng);
            }
        }

        /// <summary>A new code from <paramref name="rng"/>: each picture from a byte, bytes past the last whole multiple of the set refused, so every picture is as likely.</summary>
        public static int[] Draw(RandomNumberGenerator rng)
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            int limit = 256 - 256 % SetSize;
            var code = new int[Length];
            var one = new byte[1];
            for (int i = 0; i < Length; i++)
            {
                do
                {
                    rng.GetBytes(one);
                }
                while (one[0] >= limit);

                code[i] = one[0] % SetSize;
            }

            return code;
        }

        /// <summary>Whether <paramref name="code"/> is <see cref="Length"/> indices of the set.</summary>
        public static bool IsCode(IReadOnlyList<int> code)
        {
            if (code == null || code.Count != Length)
            {
                return false;
            }

            foreach (int i in code)
            {
                if (i < 0 || i >= SetSize)
                {
                    return false;
                }
            }

            return true;
        }

        // ---------------------------------------------------------------- forms

        /// <summary>The canonical form the proofs are keyed on: <c>pictures:</c> and each index as two lowercase hex digits.</summary>
        public static string ToPassword(IReadOnlyList<int> code)
        {
            if (!IsCode(code))
            {
                throw new ArgumentException("not a picture code", nameof(code));
            }

            var sb = new StringBuilder(PasswordPrefix, PasswordPrefix.Length + 2 * Length);
            foreach (int i in code)
            {
                sb.Append(i.ToString("x2", CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>The code of a canonical form (<see cref="ToPassword"/>, any case); false for anything else.</summary>
        public static bool TryFromPassword(string password, out int[] code)
        {
            code = null;
            string s = (password ?? "").Trim();
            if (s.Length != PasswordPrefix.Length + 2 * Length || !s.StartsWith(PasswordPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var c = new int[Length];
            for (int i = 0; i < Length; i++)
            {
                if (!int.TryParse(s.Substring(PasswordPrefix.Length + 2 * i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v) || v >= SetSize)
                {
                    return false;
                }

                c[i] = v;
            }

            code = c;
            return true;
        }

        /// <summary>The code's names, a space between: English, or as <paramref name="name"/> gives them (a translation).</summary>
        public static string ToNames(IReadOnlyList<int> code, Func<string, string> name = null)
        {
            var parts = new string[code.Count];
            for (int i = 0; i < code.Count; i++)
            {
                string english = s_Pictures[code[i]].Name;
                parts[i] = name?.Invoke(english) ?? english;
            }

            return string.Join(" ", parts);
        }

        /// <summary>The code as emoji, a space between.</summary>
        public static string ToEmoji(IReadOnlyList<int> code)
        {
            var parts = new string[code.Count];
            for (int i = 0; i < code.Count; i++)
            {
                parts[i] = s_Pictures[code[i]].Emoji;
            }

            return string.Join(" ", parts);
        }

        /// <summary>
        /// A password as the proofs take it: a picture code in any form
        /// <see cref="TryParse"/> reads becomes its canonical form, on the host
        /// and on the joiner alike; anything else is left as it is.
        /// </summary>
        public static string Normalise(string password, Func<string, string> name = null) =>
            TryParse(password, out int[] code, name) ? ToPassword(code) : password ?? "";

        // ---------------------------------------------------------------- reading text

        /// <summary>
        /// Reads a code from text: its canonical form; or its pictures as
        /// emoji or names, in English or as <paramref name="name"/> gives them
        /// (the shown language), in any case, with any spaces or punctuation
        /// between them or none. Exactly <see cref="Length"/> pictures, each
        /// read one way only; digits, other symbols or unknown words make it
        /// no code (then it is a typed password).
        /// </summary>
        public static bool TryParse(string text, out int[] code, Func<string, string> name = null)
        {
            code = null;
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextChars)
            {
                return false;
            }

            if (TryFromPassword(text, out code))
            {
                return true;
            }

            text = text.Normalize(NormalizationForm.FormC);
            Dictionary<string, int> keys = Keys(name, out int longest);
            var found = new List<int>(Length);
            var letters = new StringBuilder();
            Dictionary<int, int> byCodePoint = ByCodePoint();
            for (int i = 0; i < text.Length;)
            {
                int cp = char.ConvertToUtf32(text, i);
                int n = char.IsSurrogatePair(text, i) ? 2 : 1;
                if (IsJoiner(cp))
                {
                    // Variation selectors are marks too: never part of a word.
                }
                else if (char.IsLetter(text, i) || CharUnicodeInfo.GetUnicodeCategory(text, i) == UnicodeCategory.NonSpacingMark)
                {
                    letters.Append(text.Substring(i, n).ToLowerInvariant());
                }
                else if (byCodePoint.TryGetValue(cp, out int picture))
                {
                    if (!Segment(letters, keys, longest, found))
                    {
                        return false;
                    }

                    found.Add(picture);
                }
                else if (!IsBetween(text, i, cp))
                {
                    return false;
                }

                if (found.Count > Length)
                {
                    return false;
                }

                i += n;
            }

            if (!Segment(letters, keys, longest, found) || found.Count != Length)
            {
                return false;
            }

            code = found.ToArray();
            return true;
        }

        /// <summary>The emoji joiner and the variation selectors, which text may carry after an emoji.</summary>
        static bool IsJoiner(int cp) => cp == 0xFE0F || cp == 0xFE0E || cp == 0x200D;

        /// <summary>What may stand between pictures: spaces, punctuation and plain ASCII symbols.</summary>
        static bool IsBetween(string text, int i, int cp) =>
            char.IsWhiteSpace(text, i) || char.IsPunctuation(text, i) || char.IsSeparator(text, i)
            || (cp < 0x80 && char.IsSymbol(text, i));

        /// <summary>The names to read, folded (lowercase letters only), each to its picture; -1 for a name two pictures share.</summary>
        static Dictionary<string, int> Keys(Func<string, string> name, out int longest)
        {
            var keys = new Dictionary<string, int>(StringComparer.Ordinal);
            longest = 0;
            for (int i = 0; i < s_Pictures.Length; i++)
            {
                AddKey(keys, Fold(s_Pictures[i].Name), i, ref longest);
                if (name != null)
                {
                    AddKey(keys, Fold(name(s_Pictures[i].Name)), i, ref longest);
                }
            }

            return keys;
        }

        static void AddKey(Dictionary<string, int> keys, string key, int picture, ref int longest)
        {
            if (key.Length == 0)
            {
                return;
            }

            keys[key] = keys.TryGetValue(key, out int had) && had != picture ? -1 : picture;
            longest = Math.Max(longest, key.Length);
        }

        /// <summary>A name as text is read: composed, lowercase, letters only.</summary>
        internal static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return "";
            }

            s = s.Normalize(NormalizationForm.FormC);
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (!IsJoiner(s[i]) && (char.IsLetter(s, i) || CharUnicodeInfo.GetUnicodeCategory(s, i) == UnicodeCategory.NonSpacingMark))
                {
                    sb.Append(char.ToLowerInvariant(s[i]));
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// The pictures named by a run of letters (the text between two
        /// emoji, its spaces dropped), added to <paramref name="found"/>; false
        /// when they cannot be read, or can be read two ways.
        /// </summary>
        static bool Segment(StringBuilder letters, Dictionary<string, int> keys, int longest, List<int> found)
        {
            if (letters.Length == 0)
            {
                return true;
            }

            string s = letters.ToString();
            letters.Clear();
            int n = s.Length;

            // ways[i]: how many readings the letters from i on have (0, 1, or 2 for "more than one"); next[i]: where the first picture of the one reading ends.
            var ways = new int[n + 1];
            var next = new int[n + 1];
            var picture = new int[n + 1];
            ways[n] = 1;
            for (int i = n - 1; i >= 0; i--)
            {
                for (int j = i + 1; j <= n && j - i <= longest; j++)
                {
                    if (ways[j] == 0 || !keys.TryGetValue(s.Substring(i, j - i), out int p))
                    {
                        continue;
                    }

                    int w = p < 0 ? 2 : ways[j];
                    if (ways[i] == 0)
                    {
                        next[i] = j;
                        picture[i] = p;
                    }

                    ways[i] = Math.Min(2, ways[i] + w);
                }
            }

            if (ways[0] != 1)
            {
                return false;
            }

            for (int i = 0; i < n; i = next[i])
            {
                found.Add(picture[i]);
            }

            return true;
        }
    }
}
