using LiteNetLibManager;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace MultiplayerARPG
{
    public partial class DefaultHitRegistrationManager : MonoBehaviour, IHitRegistrationManager
    {
        public const int MAX_VALIDATE_QUEUE_SIZE = 16;

        [FormerlySerializedAs("hitValidationBuffer")]
        [Tooltip("Extra reach allowed on top of the damage info's max hit distance (lag).")]
        public float hitRangeBuffer = 8f;
        protected GameObject _hitBoxObject;
        protected Transform _hitBoxTransform;

        protected static readonly Dictionary<string, HitValidateData> s_validatingHits = new Dictionary<string, HitValidateData>();
        protected static readonly Dictionary<uint, Queue<string>> s_removingQueues = new Dictionary<uint, Queue<string>>();
        protected static readonly List<HitRegisterData> s_registeringHits = new List<HitRegisterData>();

        void Start()
        {
            _hitBoxObject = new GameObject("_testHitBox");
            _hitBoxTransform = _hitBoxObject.transform;
            _hitBoxTransform.parent = transform;
        }

        void OnDestroy()
        {
            if (_hitBoxObject != null)
                Destroy(_hitBoxObject);
        }

        private void AppendValidatingData(BaseGameEntity attacker, string id, HitValidateData hitValidateData)
        {
            uint objectId = attacker.ObjectId;
            Queue<string> removingQueue;
            if (!s_removingQueues.TryGetValue(objectId, out removingQueue))
            {
                s_removingQueues[objectId] = removingQueue = new Queue<string>();
                // Object IDs are not reused, so nothing else ever removes a despawned attacker's data
                attacker.onNetworkDestroy -= OnAttackerNetworkDestroy;
                attacker.onNetworkDestroy += OnAttackerNetworkDestroy;
            }
            while (removingQueue.Count >= MAX_VALIDATE_QUEUE_SIZE)
            {
                s_validatingHits.Remove(removingQueue.Dequeue());
            }
            removingQueue.Enqueue(id);
            s_validatingHits[id] = hitValidateData;
        }

        private static void OnAttackerNetworkDestroy(BaseGameEntity attacker, byte reasons)
        {
            attacker.onNetworkDestroy -= OnAttackerNetworkDestroy;
            uint objectId = attacker.ObjectId;
            if (!s_removingQueues.TryGetValue(objectId, out Queue<string> removingQueue))
                return;
            foreach (string id in removingQueue)
            {
                s_validatingHits.Remove(id);
            }
            s_removingQueues.Remove(objectId);
        }

        public HitValidateData GetHitValidateData(BaseGameEntity attacker, int simulateSeed)
        {
            string id = HitRegistrationUtils.MakeValidateId(attacker.ObjectId, simulateSeed);
            if (s_validatingHits.TryGetValue(id, out HitValidateData hitValidateData))
                return hitValidateData;
            return null;
        }

        public void PrepareHitRegValidation(BaseGameEntity attacker, int simulateSeed, float[] triggerDurations, byte fireSpread, DamageInfo damageInfo, List<DamageElementMinMaxFloatAmounts> damageAmounts, WeaponHandlingState weaponHandlingState, CharacterItem weapon, BaseSkill skill, int skillLevel)
        {
            string id = HitRegistrationUtils.MakeValidateId(attacker.ObjectId, simulateSeed);
            bool appending = false;
            if (!s_validatingHits.TryGetValue(id, out HitValidateData hitValidateData))
            {
                hitValidateData = new HitValidateData();
                hitValidateData.AttackerPosition = attacker.EntityTransform.position;
                appending = true;
            }

            hitValidateData.Attacker = attacker;
            hitValidateData.TriggerDurations = triggerDurations;
            hitValidateData.FireSpread = fireSpread;
            hitValidateData.DamageInfo = damageInfo;
            hitValidateData.DamageAmounts = damageAmounts;
            hitValidateData.WeaponHandlingState = weaponHandlingState;
            hitValidateData.Weapon = weapon;
            hitValidateData.Skill = skill;
            hitValidateData.SkillLevel = skillLevel;
            if (!appending)
            {
                // Just update the data
                s_validatingHits[id] = hitValidateData;
            }
            else
            {
                // Addpend new data
                AppendValidatingData(attacker, id, hitValidateData);
            }
        }

        public void PrepareHitRegData(HitRegisterData hitRegisterData)
        {
            s_registeringHits.Add(hitRegisterData);
        }

        public bool PerformValidation(BaseGameEntity attacker, HitRegisterData hitData)
        {
            if (attacker == null)
                return false;

            string id = HitRegistrationUtils.MakeValidateId(attacker.ObjectId, hitData.SimulateSeed);
            if (!s_validatingHits.TryGetValue(id, out HitValidateData hitValidateData))
            {
                // No validating data
                Logging.LogError($"Cannot find hit validating data, it must be prepared (then confirm damages, and perform validation later)");
                return false;
            }

            if (hitData.TriggerIndex >= hitValidateData.DamageAmounts.Count)
            {
                // No damage applied (may not have enough ammo)
                return false;
            }

            if (hitData.SpreadIndex > hitValidateData.FireSpread)
            {
                // Client claims a spread index that this attack never launched (would bypass already-hit dedupe)
                return false;
            }

            uint objectId = hitData.HitObjectId;
            string hitObjectId = HitRegistrationUtils.MakeHitObjectId(hitData.TriggerIndex, hitData.SpreadIndex, hitData.HitObjectId);
            if (hitValidateData.HitObjects.Contains(hitObjectId))
            {
                // Already hit
                return false;
            }

            int hitBoxIndex = hitData.HitBoxIndex;
            if (!BaseGameNetworkManager.Singleton.TryGetEntityByObjectId(objectId, out DamageableEntity damageableEntity) ||
                hitBoxIndex < 0 || hitBoxIndex >= damageableEntity.HitBoxes.Length)
            {
                // Can't find target or invalid hitbox
                return false;
            }

            DamageableHitBox hitBox = damageableEntity.HitBoxes[hitBoxIndex];
            if (hitValidateData.DamageInfo != null)
            {
                // Range check from the server-side attacker position at fire time, so movement during flight does not matter. HitOrigin is client-supplied, bounded by the hit box test in IsHit
                float maxHitDistance = hitValidateData.DamageInfo.GetMaxHitDistance();
                float hitBoxMaxExtents = Mathf.Max(hitBox.Bounds.extents.x, hitBox.Bounds.extents.y, hitBox.Bounds.extents.z);
                if (Vector3.Distance(hitValidateData.AttackerPosition, hitData.HitOrigin) > maxHitDistance + hitBoxMaxExtents + hitRangeBuffer)
                    return false;
            }
            if (!hitValidateData.DamageInfo?.IsHitValid(hitValidateData, hitData, hitBox) ?? false)
            {
                // Not valid
                return false;
            }

            if (!IsHit(attacker, hitValidateData, hitData, hitBox))
            {
                // Not hit
                return false;
            }

            string hitId = HitRegistrationUtils.MakeHitRegId(hitData.TriggerIndex, hitData.SpreadIndex);
            if (!hitValidateData.HitsCount.TryGetValue(hitId, out int hitCount))
            {
                // Set hit count to 0, if it is not in collection
                hitCount = 0;
            }
            hitValidateData.HitsCount[hitId] = ++hitCount;

            // Yes, it is hit
            hitBox.ReceiveDamage(attacker.EntityTransform.position, attacker.GetInfo(), hitValidateData.DamageAmounts[hitData.TriggerIndex], hitValidateData.Weapon, hitValidateData.Skill, hitValidateData.SkillLevel, hitData.SimulateSeed);
            hitValidateData.HitObjects.Add(hitObjectId);
            return true;
        }

        private bool IsHit(BaseGameEntity attacker, HitValidateData hitValidateData, HitRegisterData hitData, DamageableHitBox hitBox)
        {
            long timestamp = BaseGameNetworkManager.Singleton.ServerTimestamp;
            long halfRtt = attacker.Player != null ? (attacker.Player.Rtt / 2) : 0;
            long targetTime = timestamp - halfRtt;
            DamageableHitBox.TransformHistory transformHistory = hitBox.GetTransformHistory(timestamp, targetTime);
            _hitBoxTransform.position = transformHistory.Bounds.center;
            _hitBoxTransform.rotation = transformHistory.Rotation;
            Vector3 alignedHitPoint = _hitBoxTransform.InverseTransformPoint(hitData.HitOrigin);
            float maxExtents = Mathf.Max(transformHistory.Bounds.extents.x, transformHistory.Bounds.extents.y, transformHistory.Bounds.extents.z);
            return Vector3.Distance(Vector3.zero, alignedHitPoint) <= maxExtents + hitRangeBuffer;
        }

        public void ClearData()
        {
            foreach (HitValidateData hitValidateData in s_validatingHits.Values)
            {
                if (hitValidateData.Attacker != null)
                    hitValidateData.Attacker.onNetworkDestroy -= OnAttackerNetworkDestroy;
            }
            s_validatingHits.Clear();
            s_removingQueues.Clear();
            s_registeringHits.Clear();
        }
    }
}
