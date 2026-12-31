using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Health and the one stamina bar shared by reeling, swinging, blocking and dodging.
    /// Stamina refills after a short pause, Souls-style.
    /// </summary>
    public class PlayerStats : MonoBehaviour
    {
        public float MaxHealth = 100f;
        public float MaxStamina = 100f;
        public float StaminaRegen = 35f;        // per second
        public float RegenDelay = 0.7f;         // pause after spending before refill starts
        public int Snacks = 3;
        public float SnackHeal = 45f;

        public float Health { get; private set; }
        public float Stamina { get; private set; }
        public bool IsDead => Health <= 0f;
        public bool Blocking { get; set; }
        public bool Invulnerable { get; set; }
        public float LastHitTime { get; private set; } = -10f;

        float regenBlockedUntil;
        Vector3 spawnPoint;
        float respawnAt = -1f;

        public System.Action OnDied;
        public System.Action OnRespawned;

        /// <summary>Knocked down in co-op: a friend can revive you before you respawn.</summary>
        public bool Downed { get; private set; }
        public float RespawnIn => respawnAt > 0f ? Mathf.Max(0f, respawnAt - Time.time) : 0f;
        public const float DownedTime = 20f;
        Vector3 fellAt;

        void Awake()
        {
            ApplyProgression();
            Health = MaxHealth;
            Stamina = MaxStamina;
            spawnPoint = transform.position;
        }

        /// <summary>Picks up Vigor and Endurance levels. Levelling up also tops you up.</summary>
        public void ApplyProgression()
        {
            float oldMaxH = MaxHealth, oldMaxS = MaxStamina;
            MaxHealth = Progression.MaxHealth;
            MaxStamina = Progression.MaxStamina;
            if (MaxHealth > oldMaxH) Health += MaxHealth - oldMaxH;
            if (MaxStamina > oldMaxS) Stamina += MaxStamina - oldMaxS;
            Health = Mathf.Min(Health, MaxHealth);
            Stamina = Mathf.Min(Stamina, MaxStamina);
        }

        void OnEnable() => Progression.Changed += ApplyProgression;
        void OnDisable() => Progression.Changed -= ApplyProgression;

        void Update()
        {
            if (IsDead)
            {
                if (respawnAt > 0f && Time.time >= respawnAt) Respawn();
                return;
            }
            if (Time.time >= regenBlockedUntil)
                Stamina = Mathf.Min(MaxStamina, Stamina + StaminaRegen * Time.deltaTime);
        }

        /// <summary>Spends stamina for an action. Allowed while any stamina remains (can dip to zero), like Souls.</summary>
        public bool TrySpend(float amount)
        {
            if (IsDead || Stamina <= 0.5f) return false;
            Stamina = Mathf.Max(0f, Stamina - amount);
            regenBlockedUntil = Time.time + RegenDelay;
            return true;
        }

        /// <summary>Continuous drain (reeling). Returns false when empty.</summary>
        public bool Drain(float perSecond)
        {
            if (IsDead || Stamina <= 0f) return false;
            Stamina = Mathf.Max(0f, Stamina - perSecond * Time.deltaTime);
            regenBlockedUntil = Time.time + RegenDelay * 0.5f;
            return Stamina > 0f;
        }

        /// <summary>Takes a hit. Returns true if it landed.</summary>
        public bool TakeHit(float damage, Vector3 from)
        {
            if (IsDead || Invulnerable) return false;
            if (Blocking)
            {
                // Blocking costs stamina; a guard break lets some damage through.
                Vector3 toAttacker = from - transform.position;
                toAttacker.y = 0f;
                bool facing = Vector3.Dot(transform.forward, toAttacker.normalized) > 0.2f;
                if (facing)
                {
                    float cost = damage * 1.2f;
                    if (Stamina >= cost)
                    {
                        TrySpend(cost);
                        GameState.Say("Blocked!", Toon.Steel);
                        Juice.Pow(transform.position + Vector3.up * 1.8f, "CLANG!", Toon.Steel, 1f);
                        Sfx.At(Sfx.S.Clang, transform.position);
                        Juice.Sparks(transform.position + transform.forward * 0.6f + Vector3.up * 1f, Color.white, 4);
                        GameInput.Rumble(0.3f, 0.5f, 0.12f);
                        return false;
                    }
                    TrySpend(cost);
                    damage *= 0.5f;
                    GameState.Say("Guard broken!", Toon.Orange);
                }
            }
            Health = Mathf.Max(0f, Health - damage);
            LastHitTime = Time.time;
            GameInput.Rumble(0.9f, 0.6f, 0.3f);
            Juice.Pow(transform.position + Vector3.up * 2f, "OOF!", Toon.Red, 1.1f);
            Sfx.At(Sfx.S.Oof, transform.position);
            Sfx.At(Sfx.S.Thud, transform.position, 0.6f);
            Juice.Shake(0.4f);
            if (IsDead && Net.Online && Net.PlayerCount > 1)
            {
                // Co-op: you're down, not out. Coins only drop if nobody revives you.
                Downed = true;
                fellAt = transform.position;
                GameState.Say("You're down! A friend can feed you a snack to revive you.", Toon.Orange);
                respawnAt = Time.time + DownedTime;
                OnDied?.Invoke();
                Sfx.Ui(Sfx.S.Death, 0.8f);
            }
            else if (IsDead)
            {
                bool hadCoins = Progression.Coins > 0;
                GameState.Say(hadCoins ? "You got eaten. Your coins are where you fell..." : "You got eaten.", Toon.Red);
                if (hadCoins || Progression.HasLostCoins)
                {
                    Progression.DropCoinsAt(transform.position);
                    LostCoins.SpawnIfAny();
                }
                respawnAt = Time.time + 2.5f;
                OnDied?.Invoke();
                Sfx.Ui(Sfx.S.Death, 0.8f);
            }
            return true;
        }

        public bool EatSnack()
        {
            if (Snacks <= 0 || IsDead || Health >= MaxHealth) return false;
            Snacks--;
            Health = Mathf.Min(MaxHealth, Health + SnackHeal);
            GameState.Say("Munch! Fish sandwich", Toon.Lime);
            return true;
        }

        /// <summary>Give up waiting for a friend and respawn now.</summary>
        public void RespawnNow()
        {
            if (IsDead) respawnAt = Time.time;
        }

        /// <summary>A friend fed you a snack: back up where you fell, with some health.</summary>
        public void Revive(string by)
        {
            if (!IsDead) return;
            Downed = false;
            respawnAt = -1f;
            Health = MaxHealth * 0.4f;
            Stamina = MaxStamina * 0.5f;
            GameState.Say(by + " revived you!", Toon.Lime);
            Juice.Pow(transform.position + Vector3.up * 2f, "REVIVED!", Toon.Lime, 1.2f);
            Sfx.At(Sfx.S.LevelUp, transform.position, 0.7f);
            GameInput.Rumble(0.3f, 0.3f, 0.2f);
            OnRespawned?.Invoke();
        }

        void Respawn()
        {
            if (Downed)
            {
                // Nobody came: drop your coins where you fell, as in solo.
                Downed = false;
                if (Progression.Coins > 0 || Progression.HasLostCoins)
                {
                    Progression.DropCoinsAt(fellAt);
                    LostCoins.SpawnIfAny();
                }
            }
            respawnAt = -1f;
            Health = MaxHealth;
            Stamina = MaxStamina;
            Snacks = Mathf.Max(Snacks, 3);
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            transform.position = spawnPoint;
            if (cc != null) cc.enabled = true;
            OnRespawned?.Invoke();
        }
    }
}
