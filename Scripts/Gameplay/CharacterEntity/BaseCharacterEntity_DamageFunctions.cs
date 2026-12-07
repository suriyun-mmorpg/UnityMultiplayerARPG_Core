using LiteNetLibManager;
using System.Collections.Generic;
using UnityEngine;

namespace MultiplayerARPG
{
    public partial class BaseCharacterEntity
    {
        protected bool _isKilled = false;
        protected int _beforeDamageReceivedHp = 0;
        protected readonly Dictionary<string, ReceivedDamageRecord> _receivedDamageRecords = new Dictionary<string, ReceivedDamageRecord>();

        public virtual void ValidateRecovery(EntityInfo instigator)
        {
            if (!IsServer)
                return;

            // Validate Hp
            if (CurrentHp < 0)
                CurrentHp = 0;
            if (CurrentHp > CachedData.MaxHp)
                CurrentHp = CachedData.MaxHp;
            // Validate Mp
            if (CurrentMp < 0)
                CurrentMp = 0;
            if (CurrentMp > CachedData.MaxMp)
                CurrentMp = CachedData.MaxMp;
            // Validate Stamina
            if (CurrentStamina < 0)
                CurrentStamina = 0;
            if (CurrentStamina > CachedData.MaxStamina)
                CurrentStamina = CachedData.MaxStamina;
            // Validate Food
            if (CurrentFood < 0)
                CurrentFood = 0;
            if (CurrentFood > CachedData.MaxFood)
                CurrentFood = CachedData.MaxFood;
            // Validate Water
            if (CurrentWater < 0)
                CurrentWater = 0;
            if (CurrentWater > CachedData.MaxWater)
                CurrentWater = CachedData.MaxWater;

            if (this.IsDead() && !_isKilled)
            {
                _isKilled = true;
                Killed(instigator);
            }
        }

        public virtual void Killed(EntityInfo lastAttacker)
        {
            StopAllCoroutines();
            for (int i = buffs.Count - 1; i >= 0; --i)
            {
                if (buffs[i].GetBuff().GetBuff().doNotRemoveOnDead)
                    continue;
                OnRemoveBuff(buffs[i], BuffRemoveReasons.CharacterDead);
                buffs.RemoveAt(i);
            }
            for (int i = summons.Count - 1; i >= 0; --i)
            {
                summons[i].UnSummon(this);
                summons.RemoveAt(i);
            }
            if (CurrentGameInstance.clearSkillCooldownOnDead)
            {
                skillUsages.Clear();
            }
            CallRpcOnDead();
            _receivedDamageRecords.Clear();
            onKilled?.Invoke(this, lastAttacker);
        }

        public virtual void OnRespawn()
        {
            if (!IsServer)
                return;
            _isKilled = false;
            LastGrounded = true;
            LastGroundedPosition = EntityTransform.position;
            RespawnGroundedCheckCountDown = RESPAWN_GROUNDED_CHECK_DURATION;
            RespawnInvincibleCountDown = RESPAWN_INVINCIBLE_DURATION;
            CallRpcOnRespawn();
        }

        public void RewardExp(int exp, float multiplier, RewardGivenType rewardGivenType, int giverLevel, int sourceLevel)
        {
            if (!IsServer || exp <= 0)
                return;
            if (!CurrentGameplayRule.RewardExp(this, exp, multiplier, rewardGivenType, giverLevel, sourceLevel, out int rewardedExp))
            {
                OnRewardExp(rewardGivenType, rewardedExp, false);
                return;
            }
            OnRewardExp(rewardGivenType, rewardedExp, true);
            CallRpcOnLevelUp();
        }

        public void RewardGold(int gold, float multiplier, RewardGivenType rewardGivenType, int giverLevel, int sourceLevel)
        {
            if (!IsServer || gold <= 0)
                return;
            CurrentGameplayRule.RewardGold(this, gold, multiplier, rewardGivenType, giverLevel, sourceLevel, out int rewardedGold);
            OnRewardGold(rewardGivenType, rewardedGold);
        }

        public void RewardCurrencies(IEnumerable<CurrencyAmount> currencies, float multiplier, RewardGivenType rewardGivenType, int giverLevel, int sourceLevel)
        {
            if (!IsServer || currencies == null)
                return;
            CurrentGameplayRule.RewardCurrencies(this, currencies, multiplier, rewardGivenType, giverLevel, sourceLevel);
            foreach (CurrencyAmount currency in currencies)
            {
                if (currency.currency == null || currency.amount <= 0)
                    continue;
                OnRewardCurrency(rewardGivenType, currency.currency, currency.amount);
            }
        }

        protected override DamageElementMinMaxFloatAmounts PrepareDamageAmountsForReceive(HitBoxPosition position, DamageElementMinMaxFloatAmounts damageAmounts)
        {
            float decreaseRate = 0f;
            switch (position)
            {
                case HitBoxPosition.Head:
                    decreaseRate = CachedData.HeadDamageAbsorbs;
                    break;
                case HitBoxPosition.Body:
                    decreaseRate = CachedData.BodyDamageAbsorbs;
                    break;
            }

            if (decreaseRate > 0f)
                damageAmounts.Scale(1f - decreaseRate);
            return damageAmounts;
        }

        protected override void ApplyReceiveDamage(HitBoxPosition position, Vector3 fromPosition, EntityInfo instigator, DamageElementMinMaxFloatAmounts damageAmounts, CharacterItem weapon, BaseSkill skill, int skillLevel, int randomSeed, out CombatAmountType combatAmountType, out int totalDamage)
        {
            if (instigator.TryGetEntity(out BaseCharacterEntity attackerCharacter))
            {
                // Notify enemy spotted when received damage from enemy
                NotifyEnemySpotted(attackerCharacter);

                // Notify enemy spotted when damage taken to enemy
                attackerCharacter.NotifyEnemySpotted(this);
            }

            if (!CurrentGameInstance.GameplayRule.RandomAttackHitOccurs(fromPosition, attackerCharacter, this, damageAmounts, weapon, skill, skillLevel, randomSeed, out bool isCritical, out bool isBlocked))
            {
                // Don't hit (Miss)
                combatAmountType = CombatAmountType.Miss;
                totalDamage = 0;
                return;
            }

            // Calculate damages
            combatAmountType = CombatAmountType.NormalDamage;
            float calculatingTotalDamage = 0f;
            for (int slot = 0; slot < RuntimeGameDataSlots.DamageElementCount; ++slot)
            {
                if (!damageAmounts.Contains(slot))
                    continue;
                DamageElement damageElement = RuntimeGameDataSlots.GetDamageElement(slot);
                calculatingTotalDamage += damageElement.GetDamageReducedByResistance(CachedData.IndexedResistances, CachedData.IndexedArmors,
                    CurrentGameInstance.GameplayRule.RandomAttackDamage(fromPosition, attackerCharacter, this, damageElement, damageAmounts[slot], weapon, skill, skillLevel, randomSeed));
            }

            if (attackerCharacter != null)
            {
                // If critical occurs
                if (isCritical)
                {
                    calculatingTotalDamage = CurrentGameInstance.GameplayRule.GetCriticalDamage(attackerCharacter, this, calculatingTotalDamage);
                    combatAmountType = CombatAmountType.CriticalDamage;
                }
                // If block occurs
                if (isBlocked)
                {
                    calculatingTotalDamage = CurrentGameInstance.GameplayRule.GetBlockDamage(attackerCharacter, this, calculatingTotalDamage);
                    combatAmountType = CombatAmountType.BlockedDamage;
                }
            }

            // Apply damages
            totalDamage = CurrentGameInstance.GameplayRule.GetTotalDamage(fromPosition, instigator, this, calculatingTotalDamage, weapon, skill, skillLevel);
            if (totalDamage < 0)
                totalDamage = 0;
            CurrentHp -= totalDamage;
        }

        public override void ReceivingDamage(HitBoxPosition position, Vector3 fromPosition, EntityInfo instigator, DamageElementMinMaxFloatAmounts damageAmounts, CharacterItem weapon, BaseSkill skill, int skillLevel)
        {
            _beforeDamageReceivedHp = CurrentHp;
            base.ReceivingDamage(position, fromPosition, instigator, damageAmounts, weapon, skill, skillLevel);
        }

        public override void ReceivedDamage(HitBoxPosition position, Vector3 fromPosition, EntityInfo instigator, DamageElementMinMaxFloatAmounts damageAmounts, CombatAmountType combatAmountType, int totalDamage, CharacterItem weapon, BaseSkill skill, int skillLevel, CharacterBuff buff, bool isDamageOverTime = false)
        {
            RecordRecivingDamage(instigator, totalDamage);
            base.ReceivedDamage(position, fromPosition, instigator, damageAmounts, combatAmountType, totalDamage, weapon, skill, skillLevel, buff, isDamageOverTime);
            BaseCharacterEntity attackerCharacter = null;
            if (instigator.TryGetEntity(out attackerCharacter))
                CurrentGameInstance.GameplayRule.OnCharacterReceivedDamage(attackerCharacter, this, combatAmountType, totalDamage, weapon, skill, skillLevel, buff, isDamageOverTime);

            if (combatAmountType == CombatAmountType.Miss)
                return;

            // Interrupt casting skill when receive damage
            UseSkillComponent.InterruptCastingSkill();

            // Do something when character dead
            if (this.IsDead())
            {
                AttackComponent.CancelAttack();
                UseSkillComponent.CancelSkill();
                ReloadComponent.CancelReload();

                // Call killed function, this should be called only once when dead
                ValidateRecovery(instigator);
            }
            else
            {
                // Do something with buffs when attacked
                SkillAndBuffComponent.OnAttacked();
                // Do something when skill hit target
                if (skill != null && buff.IsEmpty())
                    skill.OnSkillAttackHit(skillLevel, instigator, weapon, this);
            }
        }

        public void RecordRecivingDamage(EntityInfo instigator, int damage)
        {
            if (instigator == null)
                return;

            // If summoned by someone, summoner is attacker
            if (instigator.HasSummoner)
                instigator = instigator.Summoner;

            if (instigator == null || instigator.Id == null)
                return;

            // Add received damage entry
            if (damage > _beforeDamageReceivedHp)
                damage = _beforeDamageReceivedHp;
            if (_receivedDamageRecords.TryGetValue(instigator.Id, out ReceivedDamageRecord receivedDamageRecord))
            {
                receivedDamageRecord.Damage += damage;
            }
            else
            {
                // Only death and despawning clear the records, and each one holds its attacker, so a character
                // which is hit but not killed would keep every attacker it ever had, long after they are gone
                RemoveReceivedDamageRecordsOfDepartedAttackers();
                receivedDamageRecord = new ReceivedDamageRecord();
                receivedDamageRecord.Damage = damage;
            }
            receivedDamageRecord.Instigator = instigator;
            receivedDamageRecord.UpdatedTime = Time.unscaledTime;
            _receivedDamageRecords[instigator.Id] = receivedDamageRecord;
        }

        /// <summary>
        /// Removes the records of attackers which are no longer in the game. They count for nothing: an attacker which
        /// has left gets no reward, and a new one with the same ID starts a new record
        /// </summary>
        protected void RemoveReceivedDamageRecordsOfDepartedAttackers()
        {
            List<string> departedIds = null;
            foreach (KeyValuePair<string, ReceivedDamageRecord> entry in _receivedDamageRecords)
            {
                if (entry.Value.Instigator != null && !entry.Value.Instigator.Entity.IsNull())
                    continue;
                if (departedIds == null)
                    departedIds = new List<string>();
                departedIds.Add(entry.Key);
            }
            if (departedIds == null)
                return;
            for (int i = 0; i < departedIds.Count; ++i)
            {
                _receivedDamageRecords.Remove(departedIds[i]);
            }
        }

        public void GetReceivedDamageRecords(List<ReceivedDamageRecord> sortedReceivedDamageRecords)
        {
            sortedReceivedDamageRecords.Clear();
            foreach (ReceivedDamageRecord receivedDamageRecord in _receivedDamageRecords.Values)
            {
                sortedReceivedDamageRecords.Add(receivedDamageRecord);
            }
        }

        public void GetSortedReceivedDamageRecordsByDamage(List<ReceivedDamageRecord> sortedReceivedDamageRecords)
        {
            sortedReceivedDamageRecords.Clear();
            foreach (ReceivedDamageRecord receivedDamageRecord in _receivedDamageRecords.Values)
            {
                sortedReceivedDamageRecords.Add(receivedDamageRecord);
            }
            sortedReceivedDamageRecords.Sort((x, y) => y.Damage.CompareTo(x.Damage));
        }

        public void GetSortedReceivedDamageRecordsByTime(List<ReceivedDamageRecord> sortedReceivedDamageRecords)
        {
            sortedReceivedDamageRecords.Clear();
            foreach (ReceivedDamageRecord receivedDamageRecord in _receivedDamageRecords.Values)
            {
                sortedReceivedDamageRecords.Add(receivedDamageRecord);
            }
            sortedReceivedDamageRecords.Sort((x, y) => y.UpdatedTime.CompareTo(x.UpdatedTime));
        }
    }
}
