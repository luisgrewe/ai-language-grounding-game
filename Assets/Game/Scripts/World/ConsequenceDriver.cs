using System;
using System.Collections;
using UnityEngine;

namespace GroundingGame.World
{
    public enum ConsequenceKind
    {
        None,
        Shattered,
        Sparked,
        Fled
    }

    public class ConsequenceEvent
    {
        public ConsequenceKind kind;
        public InteractableObject subject;
        public string headline;
        public int creditCost;
        public float reputationCost;
    }

    /// <summary>
    /// Turns a mis-fetch into something that visibly happens. Fragile stock shatters, power cells
    /// spark and trip the alarm, livestock bolts. Failure needs to be funny and it needs to cost
    /// something, otherwise there is no reason to teach carefully.
    /// </summary>
    public class ConsequenceDriver : MonoBehaviour
    {
        public event Action<ConsequenceEvent> ConsequenceTriggered;

        public ConsequenceEvent ResolveMishandling(InteractableObject subject)
        {
            if (subject == null)
            {
                return null;
            }

            ConsequenceEvent result;

            if (subject.IsFragile)
            {
                result = new ConsequenceEvent
                {
                    kind = ConsequenceKind.Shattered,
                    subject = subject,
                    headline = "That one does not survive the handover.",
                    creditCost = 12,
                    reputationCost = 0.12f
                };

                StartCoroutine(Shatter(subject));
            }
            else if (subject.IsHazard)
            {
                result = new ConsequenceEvent
                {
                    kind = ConsequenceKind.Sparked,
                    subject = subject,
                    headline = "That one arcs and trips the stall alarm.",
                    creditCost = 18,
                    reputationCost = 0.18f
                };

                StartCoroutine(Spark(subject));
            }
            else if (subject.IsAlive)
            {
                result = new ConsequenceEvent
                {
                    kind = ConsequenceKind.Fled,
                    subject = subject,
                    headline = "That one panics and bolts across the market.",
                    creditCost = 8,
                    reputationCost = 0.1f
                };

                StartCoroutine(Flee(subject));
            }
            else
            {
                result = new ConsequenceEvent
                {
                    kind = ConsequenceKind.None,
                    subject = subject,
                    headline = "They didn't want that one.",
                    creditCost = 0,
                    reputationCost = 0.06f
                };
            }

            if (ConsequenceTriggered != null)
            {
                ConsequenceTriggered(result);
            }

            return result;
        }

        private IEnumerator Shatter(InteractableObject subject)
        {
            Transform t = subject.transform;
            Vector3 baseScale = t.localScale;

            for (float time = 0f; time < 0.25f; time += Time.deltaTime)
            {
                float k = time / 0.25f;
                t.localScale = baseScale * (1f - k);
                t.Rotate(Vector3.up, 720f * Time.deltaTime, Space.World);
                yield return null;
            }

            if (subject.Carryable != null)
            {
                subject.Carryable.Consume();
            }
            else
            {
                subject.gameObject.SetActive(false);
            }

            t.localScale = baseScale;
        }

        private IEnumerator Spark(InteractableObject subject)
        {
            var renderers = subject.GetComponentsInChildren<Renderer>();
            var block = new MaterialPropertyBlock();

            for (float time = 0f; time < 1.2f; time += 0.1f)
            {
                bool bright = Mathf.FloorToInt(time / 0.1f) % 2 == 0;
                Color emission = bright ? new Color(2.5f, 1.6f, 0.4f) : Color.black;

                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].GetPropertyBlock(block);
                    block.SetColor("_EmissionColor", emission);
                    renderers[i].SetPropertyBlock(block);
                }

                yield return new WaitForSeconds(0.1f);
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].GetPropertyBlock(block);
                block.SetColor("_EmissionColor", Color.black);
                renderers[i].SetPropertyBlock(block);
            }
        }

        private IEnumerator Flee(InteractableObject subject)
        {
            if (subject.Carryable != null && subject.Carryable.IsHeld)
            {
                subject.Carryable.Drop(Vector3.zero);
            }

            Vector3 start = subject.transform.position;
            Vector3 direction = new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f)).normalized;
            Vector3 target = start + direction * 9f;

            for (float time = 0f; time < 1.6f; time += Time.deltaTime)
            {
                if (subject.Carryable != null && subject.Carryable.IsHeld) yield break;
                float k = time / 1.6f;
                Vector3 position = Vector3.Lerp(start, target, k);
                position.y = start.y + Mathf.Abs(Mathf.Sin(time * 14f)) * 0.35f;
                subject.transform.position = position;
                yield return null;
            }
            if (subject.Carryable != null && !subject.Carryable.IsHeld) subject.Carryable.Consume();
        }
    }
}
