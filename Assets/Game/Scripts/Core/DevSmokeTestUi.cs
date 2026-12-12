using System.Collections;
using System.Collections.Generic;
using GroundingGame.Persistence;
using GroundingGame.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.Core
{
    /// <summary>
    /// Layout checks: every visible label stays inside its card and on screen, and its text fits
    /// its own box, at the resolutions the game is played at. Each page fills the UI with the worst
    /// strings it can get (the longest allowed word, a long model line) before it is measured.
    ///
    /// Run alone with -gguiaudit; add -gguishots DIR to keep a picture of every page at every size.
    /// The canvas is drawn through the main camera into a texture of each size, so sizes larger than
    /// the display can be checked too.
    /// </summary>
    public partial class DevSmokeTest
    {
        private static readonly Vector2Int[] AuditSizes =
        {
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440),
            new Vector2Int(1440, 900), new Vector2Int(3024, 1964)
        };

        public const string LongWord = "supercalifragilisticexpi";

        private const string LongLine =
            "Glorp! I am clearly the most magnificent assistant this market has ever seen, and I fetched the " +
            LongWord + " all by myself, obviously, without any help at all.";

        private const float Slack = 2f;

        private class AuditPage
        {
            public string name;
            public System.Func<GameContext, IEnumerator> open;
            public System.Action<GameContext> close;
        }

        private readonly List<AuditPage> auditPages = new List<AuditPage>();

        private IEnumerator RunUiAudit()
        {
            yield return new WaitForSecondsRealtime(2f);
            GameContext ctx = bootstrap != null ? bootstrap.Context : null;
            if (!Check("game context is wired", ctx != null && ctx.Companion != null))
            {
                Finish();
                yield break;
            }

            ctx.Instruct.SetFreeTextInterpreter(null);
            yield return CheckUiBounds(ctx);
            Finish();
        }

        private IEnumerator CheckUiBounds(GameContext ctx)
        {
            GameHud hud = Object.FindAnyObjectByType<GameHud>();
            Canvas canvas = hud != null ? hud.GetComponentInParent<Canvas>().rootCanvas : null;
            Camera view = Camera.main;
            if (!Check("the HUD canvas and main camera exist for the layout audit", canvas != null && view != null))
            {
                yield break;
            }

            string shots = ArgValue("-gguishots");
            FlagSet before = FeatureFlags.Snapshot();
            bool hadWord = ctx.Knowledge.Knows(LongWord);
            BuildAuditPages();

            FeatureFlags.Apply(new FlagSet { flavour = true, taughtWordsSpeech = true, askWhenUnsure = true, bluffing = true });
            if (!hadWord)
            {
                ctx.Knowledge.Teach(LongWord, AnchorId, World.WorldRegistry.DescriptorFor(AnchorId));
            }

            yield return AuditAt(ctx, canvas, null, "native " + Screen.width + "x" + Screen.height,
                new Rect(0f, 0f, Screen.width, Screen.height), null);

            foreach (Vector2Int size in AuditSizes)
            {
                RenderMode mode = canvas.renderMode;
                Camera worldCamera = canvas.worldCamera;
                float plane = canvas.planeDistance;
                RenderTexture target = view.targetTexture;
                var texture = new RenderTexture(size.x, size.y, 24);

                view.targetTexture = texture;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = view;
                canvas.planeDistance = view.nearClipPlane + 0.05f;

                yield return AuditAt(ctx, canvas, view, size.x + "x" + size.y, new Rect(0f, 0f, size.x, size.y), shots);

                canvas.renderMode = mode;
                canvas.worldCamera = worldCamera;
                canvas.planeDistance = plane;
                view.targetTexture = target;
                texture.Release();
                Destroy(texture);
                yield return null;
            }

            if (!hadWord)
            {
                ctx.Knowledge.Forget(LongWord);
            }

            FeatureFlags.Apply(before);
        }

        private IEnumerator AuditAt(GameContext ctx, Canvas canvas, Camera view, string size, Rect screen, string shots)
        {
            yield return null;
            yield return null;

            foreach (AuditPage page in auditPages)
            {
                yield return page.open(ctx);
                yield return new WaitForSecondsRealtime(0.45f);
                FinishTyping();
                Canvas.ForceUpdateCanvases();

                List<string> problems = LayoutProblems(canvas, view, screen);
                if (page.name == "brain" && ctx.Brain != null)
                {
                    AddOverlapProblems(ctx.Brain.Panel, new[] { "Ledger", "Mind", "Queue", "Feed" }, view, problems);
                }

                if (page.name == "hud")
                {
                    SpeechBubble bubble = Object.FindAnyObjectByType<SpeechBubble>();
                    if (bubble != null && bubble.Card.gameObject.activeInHierarchy)
                    {
                        AddOverlapProblems(bubble.Card, new[] { "Ledger", "Mind" }, view, problems);
                    }

                    if (CountToastLabels("Repeated audit notice.") != 1)
                    {
                        problems.Add("repeated notices were not coalesced into one toast");
                    }
                }

                Check("UI " + size + " " + page.name + ": text fits and overlays avoid the HUD", problems.Count == 0);
                for (int i = 0; i < problems.Count && i < 8; i++)
                {
                    report.AppendLine("          " + problems[i]);
                }

                if (!string.IsNullOrEmpty(shots) && view != null)
                {
                    SaveFrame(view, System.IO.Path.Combine(shots, "ui_" + size + "_" + page.name + ".png"));
                }

                page.close(ctx);
                yield return null;
            }
        }

        private static void AddOverlapProblems(RectTransform overlay, string[] hudElements, Camera view, List<string> problems)
        {
            GameHud hud = Object.FindAnyObjectByType<GameHud>();
            if (hud == null)
            {
                return;
            }

            Rect overlayBox = ScreenRect(overlay, view);
            foreach (string elementName in hudElements)
            {
                Transform element = hud.transform.Find(elementName);
                if (element == null || !element.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (overlayBox.Overlaps(ScreenRect(element as RectTransform, view)))
                {
                    problems.Add(overlay.name + " overlaps HUD " + elementName);
                }
            }
        }

        private static int CountToastLabels(string message)
        {
            GameHud hud = Object.FindAnyObjectByType<GameHud>();
            Transform feed = hud != null ? hud.transform.Find("Feed") : null;
            if (feed == null)
            {
                return 0;
            }

            int count = 0;
            foreach (TMP_Text label in feed.GetComponentsInChildren<TMP_Text>())
            {
                if (label.text == message)
                {
                    count++;
                }
            }

            return count;
        }

        private static void FinishTyping()
        {
            SpeechBubble bubble = Object.FindAnyObjectByType<SpeechBubble>();
            if (bubble != null)
            {
                bubble.RevealAll();
            }
        }

        private static void SaveFrame(Camera view, string path)
        {
            RenderTexture texture = view.targetTexture;
            view.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllBytes(path, image.EncodeToPNG());
            Destroy(image);
        }

        /// <summary>Everything on the canvas that is drawn but does not fit where it is drawn.</summary>
        private static List<string> LayoutProblems(Canvas canvas, Camera view, Rect screen)
        {
            var problems = new List<string>();
            float slack = Slack * canvas.scaleFactor;

            foreach (Image image in canvas.GetComponentsInChildren<Image>())
            {
                if (image.name != "Fill" || !Drawn(image))
                {
                    continue;
                }

                RectTransform card = image.rectTransform;
                if (!Visible(card, view, out bool clipped) || clipped)
                {
                    continue;
                }

                Rect box = ScreenRect(card, view);
                if (!Inside(box, screen, slack))
                {
                    problems.Add(PathOf(card.parent) + " leaves the screen " + Describe(box, screen));
                }
            }

            foreach (TMP_Text label in canvas.GetComponentsInChildren<TMP_Text>())
            {
                if (!Drawn(label) || string.IsNullOrEmpty(label.text))
                {
                    continue;
                }

                RectTransform rect = label.rectTransform;
                if (!Visible(rect, view, out bool clipped))
                {
                    continue;
                }

                Rect box = ScreenRect(rect, view);
                if (!clipped && !Inside(box, screen, slack))
                {
                    problems.Add(PathOf(rect) + " leaves the screen " + Describe(box, screen));
                }

                RectTransform card = CardOf(rect);
                if (!clipped && card != null)
                {
                    Rect cardBox = ScreenRect(card, view);
                    if (!Inside(box, cardBox, slack))
                    {
                        problems.Add(PathOf(rect) + " sticks out of " + card.name + " " + Describe(box, cardBox));
                    }
                }

                label.ForceMeshUpdate();
                Bounds text = label.textBounds;
                Rect own = rect.rect;
                if (text.size.x > 0f && (text.min.x < own.xMin - Slack || text.max.x > own.xMax + Slack ||
                                         text.min.y < own.yMin - Slack || text.max.y > own.yMax + Slack))
                {
                    problems.Add(PathOf(rect) + " text overflows its box (" + Mathf.RoundToInt(text.size.x) + "x" +
                                 Mathf.RoundToInt(text.size.y) + " in " + Mathf.RoundToInt(own.width) + "x" +
                                 Mathf.RoundToInt(own.height) + "): \"" + Short(label.text) + "\"");
                }
            }

            return problems;
        }

        private static bool Drawn(Graphic graphic)
        {
            if (!graphic.isActiveAndEnabled || graphic.color.a < 0.01f)
            {
                return false;
            }

            foreach (CanvasGroup group in graphic.GetComponentsInParent<CanvasGroup>())
            {
                if (group.alpha < 0.01f)
                {
                    return false;
                }

                if (group.ignoreParentGroups)
                {
                    break;
                }
            }

            return true;
        }

        /// <summary>False when a scroll mask hides it completely; clipped when the mask cuts it.</summary>
        private static bool Visible(RectTransform rect, Camera view, out bool clipped)
        {
            clipped = false;
            RectMask2D mask = rect.GetComponentInParent<RectMask2D>();
            if (mask == null)
            {
                return true;
            }

            Rect box = ScreenRect(rect, view);
            Rect window = ScreenRect(mask.rectTransform, view);
            if (!box.Overlaps(window))
            {
                return false;
            }

            clipped = !Inside(box, window, 0.5f);
            return true;
        }

        /// <summary>The card a label belongs to: the nearest parent built by UiFactory.Card, or its own parent.</summary>
        private static RectTransform CardOf(RectTransform rect)
        {
            for (Transform parent = rect.parent; parent != null; parent = parent.parent)
            {
                if (parent.Find("Fill") != null)
                {
                    return parent as RectTransform;
                }

                if (parent.GetComponent<Canvas>() != null)
                {
                    break;
                }
            }

            return rect.parent as RectTransform;
        }

        private static Rect ScreenRect(RectTransform rect, Camera view)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector3 corner in corners)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(view, corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static bool Inside(Rect inner, Rect outer, float slack)
        {
            return inner.xMin >= outer.xMin - slack && inner.xMax <= outer.xMax + slack &&
                   inner.yMin >= outer.yMin - slack && inner.yMax <= outer.yMax + slack;
        }

        private static string Describe(Rect inner, Rect outer)
        {
            return string.Format("([{0:0},{1:0}..{2:0},{3:0}] vs [{4:0},{5:0}..{6:0},{7:0}])",
                inner.xMin, inner.yMin, inner.xMax, inner.yMax, outer.xMin, outer.yMin, outer.xMax, outer.yMax);
        }

        private static string PathOf(Transform node)
        {
            string path = node.name;
            for (Transform parent = node.parent; parent != null && parent.GetComponent<Canvas>() == null; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }

            return path;
        }

        private static string Short(string text)
        {
            string flat = text.Replace('\n', ' ');
            return flat.Length <= 48 ? flat : flat.Substring(0, 47) + "…";
        }

        private static string ArgValue(string key)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == key)
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private void BuildAuditPages()
        {
            auditPages.Clear();

            auditPages.Add(new AuditPage
            {
                name = "hud",
                open = ctx => OpenHudPage(ctx),
                close = ctx =>
                {
                    SpeechBubble bubble = Object.FindAnyObjectByType<SpeechBubble>();
                    if (bubble != null)
                    {
                        bubble.Clear();
                    }
                }
            });

            auditPages.Add(new AuditPage
            {
                name = "selector",
                open = ctx => OpenSelectorPage(),
                close = ctx => ClosePrompt()
            });

            auditPages.Add(new AuditPage
            {
                name = "typed",
                open = ctx => OpenTypedPage(),
                close = ctx => ClosePrompt()
            });

            auditPages.Add(new AuditPage
            {
                name = "brain",
                open = ctx => OpenBrainPage(ctx),
                close = ctx =>
                {
                    if (ctx.Brain != null && ctx.Brain.IsOpen)
                    {
                        ctx.Brain.Toggle();
                    }
                }
            });

            auditPages.Add(new AuditPage
            {
                name = "vocabulary",
                open = ctx => OpenVocabularyPage(),
                close = ctx => Object.FindAnyObjectByType<VocabularyPanel>()?.Close()
            });

            auditPages.Add(new AuditPage
            {
                name = "pause",
                open = ctx => OpenPausePage(),
                close = ctx => Object.FindAnyObjectByType<PauseMenu>()?.Close()
            });

            AddLaterAuditPages();
        }

        private IEnumerator OpenHudPage(GameContext ctx)
        {
            ctx.Companion.Hint("Repeated audit notice.");
            ctx.Companion.Hint("Repeated audit notice.");
            ctx.Companion.Hint("Thinking it over. Press T to choose instead.");
            ctx.Companion.Hint(LongLine + " " + LongLine);
            ctx.Companion.Hint("It learned \"" + LongWord + "\" for fetching, but will not use it in anything it says.");

            SpeechBubble bubble = Object.FindAnyObjectByType<SpeechBubble>();
            if (bubble != null)
            {
                bubble.Clear();
                bubble.SayInOwnWords(LongLine + " " + LongWord + " " + LongWord, LongLine + " " + LongLine, Companion.SpeechTone.Overreach);
            }

            yield return null;

            GameHud hud = Object.FindAnyObjectByType<GameHud>();
            if (hud != null && hud.Coach != null)
            {
                hud.Coach.ActionLabel.text = "Send \"" + LongWord + "\"";
                hud.Coach.DetailLabel.text = LongLine + " " + LongLine;
            }
        }

        private IEnumerator OpenSelectorPage()
        {
            TextPromptPanel prompt = FindPrompt();
            if (prompt == null)
            {
                yield break;
            }

            string[][] options =
            {
                new[] { LongWord, "anything" },
                new[] { "any color", "red" },
                new[] { "Customer 1 (closest to leaving)", "Customer 2" }
            };

            prompt.OpenChoices("It heard: \"" + LongLine + "\"", options, new[] { 0, 0, 0 }, picked => { }, () => { }, () => { });
            yield return null;
        }

        private IEnumerator OpenTypedPage()
        {
            TextPromptPanel prompt = FindPrompt();
            if (prompt == null)
            {
                yield break;
            }

            prompt.Open("give an order", "Type an order for \"" + LongWord + "\"", LongLine, "fetch the " + LongWord,
                UiTheme.Amber, text => { }, () => { }, () => { });
            yield return null;
        }

        private IEnumerator OpenBrainPage(GameContext ctx)
        {
            if (ctx.Brain == null)
            {
                yield break;
            }

            if (!ctx.Brain.IsOpen)
            {
                ctx.Brain.Toggle();
            }

            yield return null;
            string json = "{\"model\":\"qwen2.5:7b-instruct\",\"messages\":[{\"role\":\"system\",\"content\":\"" + LongLine + LongLine + LongLine + "\"}]}";
            TMP_Text[] sections = ctx.Brain.Sections;
            for (int i = 0; i < sections.Length; i++)
            {
                sections[i].text = json + "\n" + json + "\n" + json;
            }
        }

        private IEnumerator OpenVocabularyPage()
        {
            VocabularyPanel panel = Object.FindAnyObjectByType<VocabularyPanel>();
            if (panel != null)
            {
                panel.Open();
            }

            yield return null;
        }

        private IEnumerator OpenPausePage()
        {
            PauseMenu pause = Object.FindAnyObjectByType<PauseMenu>();
            if (pause == null)
            {
                yield break;
            }

            pause.Open();
            yield return null;
            pause.FlavourLabel.text = "alien's lines: written by the local model  [ON, model not ready]";
        }

        private static TextPromptPanel FindPrompt()
        {
            return Object.FindAnyObjectByType<TextPromptPanel>(FindObjectsInactive.Include);
        }

        private static void ClosePrompt()
        {
            TextPromptPanel prompt = FindPrompt();
            if (prompt != null && prompt.IsOpen)
            {
                prompt.CloseImmediate(true);
            }
        }
    }
}
