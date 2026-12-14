using System;
using UnityEngine;

namespace GroundingGame.Stall
{
    public enum CustomerPhase
    {
        Arriving,
        Waiting,
        Leaving,
        Gone
    }

    public class Customer : MonoBehaviour
    {
        [SerializeField] private Transform moodIndicator;
        [SerializeField] private float walkSpeed = 2.2f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Vector3 targetPosition;
        private Vector3 exitPosition;
        private Renderer[] moodRenderers;
        private MaterialPropertyBlock block;
        private bool served;
        private bool cheering;
        private float cheerTime;
        private Vector3 cheerOrigin;
        private Vector3 cheerScale;
        private float mistakeTime;

        public OrderDefinition Order { get; private set; }

        public string SpokenRequest { get; private set; }

        public CustomerPhase Phase { get; private set; } = CustomerPhase.Arriving;

        public float PatienceRemaining { get; private set; }

        public float PatienceTotal { get; private set; }
        public Func<bool> AwaitingModel { private get; set; }

        public float PatienceFraction
        {
            get { return PatienceTotal <= 0f ? 1f : Mathf.Clamp01(PatienceRemaining / PatienceTotal); }
        }

        public event Action<Customer> PatienceExpired;

        public event Action<Customer> Departed;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            if (moodIndicator != null)
            {
                moodRenderers = moodIndicator.GetComponentsInChildren<Renderer>();
            }
        }

        public Vector3 QueuePosition => targetPosition;

        public void Assign(OrderDefinition order, Vector3 queuePosition, Vector3 exit, float patienceMultiplier)
        {
            Order = order;
            SpokenRequest = order != null ? order.SpokenRequest() : "...";
            targetPosition = queuePosition;
            exitPosition = exit;
            PatienceTotal = order != null ? order.patienceSeconds * Mathf.Max(0.2f, patienceMultiplier) : 60f;
            PatienceRemaining = PatienceTotal;
            Phase = CustomerPhase.Arriving;
        }

        private void Update()
        {
            if (cheering)
            {
                Cheer();
                return;
            }

            if (mistakeTime > 0f)
            {
                mistakeTime -= Time.deltaTime;
                float shake = Mathf.Sin((0.65f - mistakeTime) * 42f) * 0.08f;
                transform.localRotation = Quaternion.Euler(0f, shake * 90f, shake * 35f);
            }
            else
            {
                transform.localRotation = Quaternion.identity;
            }

            switch (Phase)
            {
                case CustomerPhase.Arriving:
                    if (MoveTowards(targetPosition))
                    {
                        Phase = CustomerPhase.Waiting;
                    }

                    break;

                case CustomerPhase.Waiting:
                    if (AwaitingModel?.Invoke() != true) PatienceRemaining -= Time.deltaTime;
                    UpdateMood();

                    if (PatienceRemaining <= 0f)
                    {
                        PatienceRemaining = 0f;
                        Leave();

                        if (PatienceExpired != null)
                        {
                            PatienceExpired(this);
                        }
                    }

                    break;

                case CustomerPhase.Leaving:
                    if (MoveTowards(exitPosition))
                    {
                        Phase = CustomerPhase.Gone;

                        if (Departed != null)
                        {
                            Departed(this);
                        }

                        Destroy(gameObject);
                    }

                    break;
            }
        }

        private bool MoveTowards(Vector3 destination)
        {
            Vector3 flat = new Vector3(destination.x, transform.position.y, destination.z);
            transform.position = Vector3.MoveTowards(transform.position, flat, walkSpeed * Time.deltaTime);

            Vector3 direction = flat - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), 6f * Time.deltaTime);
            }

            return Vector3.Distance(transform.position, flat) < 0.08f;
        }

        private void UpdateMood()
        {
            if (block == null)
            {
                block = new MaterialPropertyBlock();
            }

            if (moodRenderers == null && moodIndicator != null)
            {
                moodRenderers = moodIndicator.GetComponentsInChildren<Renderer>();
            }

            if (moodRenderers == null)
            {
                return;
            }

            Color mood = Color.Lerp(new Color(0.95f, 0.2f, 0.2f), new Color(0.3f, 0.9f, 0.4f), PatienceFraction);

            for (int i = 0; i < moodRenderers.Length; i++)
            {
                if (moodRenderers[i] == null)
                {
                    continue;
                }

                moodRenderers[i].GetPropertyBlock(block);
                block.SetColor(BaseColorId, mood);
                moodRenderers[i].SetPropertyBlock(block);
            }
        }

        public void Serve()
        {
            if (cheering || Phase == CustomerPhase.Leaving || Phase == CustomerPhase.Gone)
            {
                return;
            }

            served = true;
            Phase = CustomerPhase.Leaving;
            cheering = true;
            cheerTime = 0f;
            cheerOrigin = transform.position;
            cheerScale = transform.localScale;
        }

        public void ReactToMistake()
        {
            if (Phase == CustomerPhase.Waiting)
            {
                mistakeTime = 0.65f;
            }
        }

        private void Cheer()
        {
            cheerTime += Time.deltaTime;
            float t = Mathf.Clamp01(cheerTime / 0.42f);
            float hop = Mathf.Sin(t * Mathf.PI);
            transform.position = cheerOrigin + Vector3.up * hop * 0.5f;
            transform.localScale = cheerScale * (1f + hop * 0.2f);

            if (t < 1f)
            {
                return;
            }

            cheering = false;
            transform.position = cheerOrigin;
            transform.localScale = cheerScale;
            Leave();
        }

        public bool WasServed { get { return served; } }

        private void Leave()
        {
            if (Phase == CustomerPhase.Leaving || Phase == CustomerPhase.Gone)
            {
                return;
            }

            Phase = CustomerPhase.Leaving;
        }

        public void Configure(Transform indicator)
        {
            moodIndicator = indicator;
        }
    }
}
