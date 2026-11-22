using System;
using System.Text;

namespace GroundingGame.Persistence
{
    /// <summary>Who suggests how a "careful" order should be handled.</summary>
    public enum CareProposer
    {
        Llm,
        NearestNeighbour,
        AlwaysAsk
    }

    /// <summary>
    /// The gameplay conditions in force during a shift. Stored with every <see cref="ShiftRecord"/>
    /// so playtest results can be split by condition afterwards.
    /// </summary>
    [Serializable]
    public class FlagSet
    {
        /// <summary>Master switch for model-written lines. Off means every line comes from BarkLibrary.</summary>
        public bool flavour;

        /// <summary>The alien speaks only with words it was taught (needs flavour).</summary>
        public bool taughtWordsSpeech;

        public bool askWhenUnsure;
        public bool bluffing;
        public bool beCareful;
        public CareProposer careProposer;
        public bool voice;

        public FlagSet Clone()
        {
            return (FlagSet)MemberwiseClone();
        }

        public bool SameAs(FlagSet other)
        {
            return other != null &&
                   flavour == other.flavour &&
                   taughtWordsSpeech == other.taughtWordsSpeech &&
                   askWhenUnsure == other.askWhenUnsure &&
                   bluffing == other.bluffing &&
                   beCareful == other.beCareful &&
                   careProposer == other.careProposer &&
                   voice == other.voice;
        }

        public string Describe()
        {
            var builder = new StringBuilder();
            Append(builder, "flavour", flavour);
            Append(builder, "taught-words speech", taughtWordsSpeech && flavour);
            Append(builder, "asks when unsure", askWhenUnsure);
            Append(builder, "bluffing", bluffing);
            Append(builder, "be careful", beCareful);
            Append(builder, "voice", voice);

            if (beCareful)
            {
                builder.Append("  ·  care proposals: ").Append(CareProposerName(careProposer));
            }

            return builder.ToString();
        }

        public static string CareProposerName(CareProposer proposer)
        {
            switch (proposer)
            {
                case CareProposer.NearestNeighbour: return "nearest example";
                case CareProposer.AlwaysAsk: return "always ask";
                default: return "model";
            }
        }

        private static void Append(StringBuilder builder, string name, bool on)
        {
            if (builder.Length > 0)
            {
                builder.Append("  ·  ");
            }

            builder.Append(name).Append(on ? " on" : " off");
        }
    }

    /// <summary>
    /// The live feature switches. Set from the bootstrap's Inspector defaults, then overridden by the
    /// command line (<c>-baseline</c>, <c>-flavour off</c>, ...) and, for flavour only, the pause menu.
    /// </summary>
    public static class FeatureFlags
    {
        private static FlagSet current = new FlagSet();

        /// <summary>Bumped on every change, so a shift can tell whether conditions moved under it.</summary>
        public static int Version { get; private set; }

        public static event Action Changed;

        public static bool Flavour { get { return current.flavour; } }

        public static bool TaughtWordsSpeech { get { return current.flavour && current.taughtWordsSpeech; } }

        public static bool AskWhenUnsure { get { return current.askWhenUnsure; } }

        public static bool Bluffing { get { return current.bluffing; } }

        public static bool BeCareful { get { return current.beCareful; } }

        public static CareProposer CareProposer { get { return current.careProposer; } }

        public static bool Voice { get { return current.voice; } }

        public static FlagSet Snapshot()
        {
            return current.Clone();
        }

        public static void Apply(FlagSet flags)
        {
            if (flags == null || flags.SameAs(current))
            {
                return;
            }

            current = flags.Clone();
            Version++;
            Changed?.Invoke();
        }

        public static void SetFlavour(bool on)
        {
            FlagSet next = current.Clone();
            next.flavour = on;
            Apply(next);
        }

        /// <summary>
        /// Command-line overrides on top of <paramref name="defaults"/>. <c>-baseline</c> switches
        /// every phase 2 feature off; the individual switches then apply on top of that.
        /// </summary>
        public static FlagSet FromCommandLine(string[] args, FlagSet defaults)
        {
            FlagSet flags = defaults != null ? defaults.Clone() : new FlagSet();
            if (args == null)
            {
                return flags;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-baseline")
                {
                    flags = new FlagSet { careProposer = flags.careProposer };
                }
            }

            for (int i = 0; i < args.Length; i++)
            {
                string value = i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : string.Empty;
                bool on = value != "off" && value != "0" && value != "false";

                switch (args[i])
                {
                    case "-flavour":
                        flags.flavour = on;
                        break;
                    case "-taughtwords":
                        flags.taughtWordsSpeech = on;
                        break;
                    case "-ask":
                        flags.askWhenUnsure = on;
                        break;
                    case "-bluff":
                        flags.bluffing = on;
                        break;
                    case "-careful":
                        flags.beCareful = on;
                        break;
                    case "-voice":
                        flags.voice = on;
                        break;
                    case "-careproposer":
                        flags.careProposer = value == "nn" || value == "nearest" ? CareProposer.NearestNeighbour
                            : value == "ask" ? CareProposer.AlwaysAsk
                            : CareProposer.Llm;
                        break;
                }
            }

            return flags;
        }
    }
}
