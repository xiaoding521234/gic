using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>有序的局内卡实例与当前发牌窗口。发牌只引用实例，不移动或复制牌库里的卡。</summary>
    internal sealed class BattleCardBelt
    {
        internal const int GroupSize = 2;

        private readonly List<HandCard> _cards = new List<HandCard>();
        private readonly List<HandCard> _dealt = new List<HandCard>(GroupSize);
        private readonly List<HandCard> _materials = new List<HandCard>();
        private int _materialRevision = -1;
        private int _lastInstanceId;

        internal IReadOnlyList<HandCard> Cards => _cards;
        internal IReadOnlyList<HandCard> Dealt => _dealt;
        // 技能自动消耗未发的物品，不会替玩家改变当前二选一。
        // 货币卡（摩拉/体力）走资源池门槛，建筑产卡（Produced）仍是待购买卡，
        // 两者都不进入技能材料池——否则可绕过牌库轮换/购买流程。
        internal IReadOnlyList<HandCard> Materials
        {
            get
            {
                if (_materialRevision == Revision) return _materials;
                _materialRevision = Revision;
                _materials.Clear();
                foreach (var card in _cards)
                    if (!card.IsUnit && !card.IsCurrency && !card.IsProduced && !_dealt.Contains(card))
                        _materials.Add(card);
                return _materials;
            }
        }
        internal const int InitialAlchemyCharges = 5;
        internal const int MaxAlchemyCharges = 10;

        internal int NextIndex { get; private set; }
        internal int Group { get; private set; }
        internal int Revision { get; private set; }
        internal int AlchemyCharges { get; private set; } = InitialAlchemyCharges;
        internal int NextAlchemyChargeTick { get; private set; } = BattleSimState.AlchemyChargeIntervalTicks;
        internal int StaminaSpentTowardActionCard { get; private set; }
        internal readonly List<int> FirstDeployedUnits = new List<int>();
        internal readonly Dictionary<int, (int burst, int defense, string follow, int routeX, int routeZ, bool routeEnabled)> ActionPolicies
            = new Dictionary<int, (int burst, int defense, string follow, int routeX, int routeZ, bool routeEnabled)>();

        /// <summary>牌库与当前手牌中同种卡的总数，不限来源。</summary>
        internal int Count(CardId id)
        {
            int count = 0;
            foreach (var card in _cards)
                if (card.AsCardId() == id) count += card.count;
            return count;
        }

        /// <summary>牌库中待购物品的实际数量（含当前组；购买拆堆可让当前组暂时超过两张）。</summary>
        internal int CountProduced(CardId id)
        {
            int count = 0;
            foreach (var card in _cards)
                if (card.IsProduced && card.AsCardId() == id) count += card.count;
            return count;
        }

        /// <summary>下一组从牌头起的落点（NextIndex 越界时回绕；count=0 返回 0）。</summary>
        internal int NextGroupStart(int cardCount)
            => cardCount <= 0 ? 0 : NextIndex % cardCount;

        internal HandCard Append(CardId id, int count, int durability, HandCardSource source)
            => Append(id, count, durability, source, out _);

        internal void ConfigureSpecialCard(int instanceId, int kind)
        {
            var card = _cards.FirstOrDefault(c => c.instanceId == instanceId);
            if (card == null || (card.Source != HandCardSource.Action && card.Source != HandCardSource.Constellation)) return;
            card.actionKind = kind;
            Revision++;
        }

        internal HandCard AppendSpecial(HandCardSource source, UnitName owner, SkillName skill)
        {
            if (source != HandCardSource.Action && source != HandCardSource.Constellation) return null;
            var card = new HandCard(new CardId(owner), 1, source)
            {
                instanceId = ++_lastInstanceId,
                actionOwnerUnit = (int)owner,
                actionSkillId = (int)skill,
            };
            _cards.Add(card);
            Revision++;
            return card;
        }

        internal HandCard InsertSpecialNextGroup(HandCardSource source, UnitName owner, SkillName skill)
        {
            var card = AppendSpecial(source, owner, skill);
            if (card != null) InsertNextGroup(new[] { card });
            return card;
        }

        internal void InsertNextGroup(IReadOnlyList<HandCard> cards)
        {
            if (cards == null || cards.Count == 0) return;
            int insertIndex = NextGroupStart(_cards.Count);
            if (_dealt.Count > 0)
            {
                insertIndex = 0;
                foreach (var dealt in _dealt) insertIndex = Math.Max(insertIndex, _cards.IndexOf(dealt) + 1);
            }
            var moved = new List<HandCard>();
            foreach (var card in cards)
                if (card != null && _cards.Contains(card) && !moved.Contains(card))
                {
                    int at = _cards.IndexOf(card);
                    _cards.RemoveAt(at);
                    if (at < insertIndex) insertIndex--;
                    moved.Add(card);
                }
            if (moved.Count == 0) return;
            _cards.InsertRange(Math.Max(0, Math.Min(insertIndex, _cards.Count)), moved);
            Revision++;
        }

        internal void ReplaceNextGroupWith(IReadOnlyList<HandCard> cards)
        {
            if (cards == null || cards.Count == 0) return;
            int start = _dealt.Count > 0 ? _cards.IndexOf(_dealt[_dealt.Count - 1]) + 1 : NextGroupStart(_cards.Count);
            int count = Math.Min(GroupSize, Math.Max(0, _cards.Count - start));
            for (int i = count - 1; i >= 0; i--) RemoveAt(start + i);
            var insert = new List<HandCard>();
            foreach (var card in cards)
                if (card != null && _cards.Contains(card)) { _cards.Remove(card); insert.Add(card); }
            _cards.InsertRange(Math.Max(0, Math.Min(start, _cards.Count)), insert);
            NextIndex = start;
            FillDealt();
            Revision++;
        }

        internal HandCard FindCard(int instanceId) => _cards.FirstOrDefault(c => c.instanceId == instanceId);

        internal IReadOnlyList<HandCard> PendingConstellations(UnitName owner)
            => _cards.Where(c => c.Source == HandCardSource.Constellation
                && c.actionOwnerUnit == (int)owner).ToArray();

        internal bool HasPendingConstellation(UnitName owner, int skillId)
            => _cards.Any(c => c.Source == HandCardSource.Constellation
                && c.actionOwnerUnit == (int)owner && c.actionSkillId == skillId);

        internal void RemoveSpecialCard(int instanceId)
        {
            int index = _cards.FindIndex(c => c.instanceId == instanceId
                && (c.Source == HandCardSource.Action || c.Source == HandCardSource.Constellation));
            if (index >= 0) RemoveAt(index);
        }

        internal bool TryDestroyActionCard(int instanceId, int group, out HandCard removed)
        {
            removed = FindDealt(instanceId, group);
            if (removed == null || removed.Source != HandCardSource.Action) return false;
            removed = removed.Clone();
            RemoveAt(_cards.IndexOf(FindDealt(instanceId, group)));
            Deal();
            return true;
        }

        internal bool TryPlayActionCard(int instanceId, int group, int requestedSkillId, out HandCard card)
        {
            card = FindDealt(instanceId, group);
            if (card == null || (card.Source != HandCardSource.Action && card.Source != HandCardSource.Constellation)
                || card.actionSkillId != requestedSkillId) return false;
            if (card.Source == HandCardSource.Action)
            {
                var index = _cards.IndexOf(card);
                if (index < 0) return false;
                card = card.Clone();
                RemoveAt(index);
            }
            else
            {
                var selected = card;
                card = selected.Clone();
                var removedIds = new HashSet<int>();
                for (int i = _cards.Count - 1; i >= 0; i--)
                    if (_cards[i].Source == HandCardSource.Constellation
                        && _cards[i].actionOwnerUnit == selected.actionOwnerUnit
                        && _cards[i].instanceId != selected.instanceId)
                        removedIds.Add(_cards[i].instanceId);
                for (int i = _dealt.Count - 1; i >= 0; i--)
                    if (removedIds.Contains(_dealt[i].instanceId)) _dealt.RemoveAt(i);
                for (int i = _cards.Count - 1; i >= 0; i--)
                    if (_cards[i].instanceId == selected.instanceId || removedIds.Contains(_cards[i].instanceId))
                        _cards.RemoveAt(i);
                Revision++;
            }
            Deal();
            return true;
        }

        internal bool RecordStaminaSpend(int amount, Func<List<HandCard>, HandCard> choose)
        {
            if (amount <= 0 || choose == null) return false;
            bool changed = false;
            StaminaSpentTowardActionCard += amount;
            while (StaminaSpentTowardActionCard >= 200)
            {
                StaminaSpentTowardActionCard -= 200;
                changed = true;
                var candidates = _cards.FindAll(c => c.Source == HandCardSource.Action);
                var selected = choose(candidates);
                if (selected != null)
                {
                    var card = AppendSpecial(HandCardSource.Action,
                        (UnitName)selected.actionOwnerUnit, (SkillName)selected.actionSkillId);
                    InsertNextGroup(new[] { card });
                }
            }
            return changed;
        }

        internal bool MarkFirstDeployment(UnitName owner)
        {
            int id = (int)owner;
            if (FirstDeployedUnits.Contains(id)) return false;
            FirstDeployedUnits.Add(id);
            FirstDeployedUnits.Sort();
            return true;
        }

        internal void SetActionPolicy(UnitName owner, int kind, int x, int z, string follow)
        {
            ActionPolicies.TryGetValue((int)owner, out var policy);
            if (kind == 1) { policy.routeX = x; policy.routeZ = z; policy.routeEnabled = true; }
            else if (kind == 2) policy.burst = x; // 1=burst first, 0=Enso first
            else if (kind == 3) policy.follow = follow;
            else if (kind == 4) policy.defense = x; // 1=defense, 0=attack
            ActionPolicies[(int)owner] = policy;
        }

        internal (int burst, int defense, string follow, int routeX, int routeZ, bool routeEnabled) Policy(UnitName owner)
            => ActionPolicies.TryGetValue((int)owner, out var value) ? value : (0, 0, null, 0, 0, false);

        /// <summary>获得卡牌；物品并入牌头最近的同键堆，单位始终逐张占槽。</summary>
        internal HandCard Append(CardId id, int count, int durability, HandCardSource source, out bool createdEntry)
        {
            createdEntry = false;
            if (count <= 0 || id.value <= 0) return null;
            if (id.cardType == CardType.Item)
            {
                var candidate = new HandCard(id, count, source) { durability = durability };
                foreach (var existing in _cards)
                {
                    if (!SameStack(existing, candidate)) continue;
                    existing.count += count;
                    Revision++;
                    return existing;
                }
                candidate.instanceId = ++_lastInstanceId;
                _cards.Add(candidate);
                createdEntry = true;
                Revision++;
                return candidate;
            }

            HandCard added = null;
            for (int i = 0; i < count; i++)
            {
                added = new HandCard(id, 1, source) { durability = durability, instanceId = ++_lastInstanceId };
                _cards.Add(added);
            }
            createdEntry = added != null;
            Revision++;
            return added;
        }

        /// <summary>
        /// 购买手牌区产卡：新建已购实例并插入当前标准手牌末尾（扩展手牌），不轮换、不推进产线；
        /// 下一轮换恢复两张。牌库游标保持不重复发到这张新卡。
        /// </summary>
        internal HandCard AppendPurchasedToDealt(CardId id, int durability = 0)
        {
            if (id.value <= 0) return null;
            var card = new HandCard(id, 1, HandCardSource.PurchasedFreeDeploy)
            {
                durability = Math.Max(0, durability),
                instanceId = ++_lastInstanceId,
            };
            int insertIndex = _cards.Count;
            _cards.Add(card);
            _dealt.Add(card);
            if (insertIndex <= NextIndex) NextIndex++;
            Revision++;
            return card;
        }

        /// <summary>物品同 ID、同耐久且购买状态相同才堆叠；普通与已购都属于已拥有。</summary>
        private static bool SameStack(HandCard a, HandCard b)
            => a != null && b != null && !a.IsUnit && !b.IsUnit && a.AsCardId() == b.AsCardId()
                && a.durability == b.durability && a.IsProduced == b.IsProduced;

        /// <summary>把本批产卡插到当前轮换窗口，并按原组号重发两张；原当前组依次顺延。</summary>
        internal void InsertPriority(IReadOnlyList<HandCard> priority)
        {
            if (priority == null || priority.Count == 0) return;
            int insertIndex = _dealt.Count > 0 ? _cards.IndexOf(_dealt[0]) : 0;
            if (insertIndex < 0) insertIndex = NextGroupStart(_cards.Count);
            var moved = new List<HandCard>(priority.Count);
            foreach (var card in priority)
            {
                if (card == null || moved.Contains(card)) continue;
                int index = _cards.IndexOf(card);
                if (index < 0) continue;
                _cards.RemoveAt(index);
                if (index < insertIndex) insertIndex--;
                moved.Add(card);
            }
            if (moved.Count == 0) return;
            _dealt.Clear();
            insertIndex = Math.Max(0, Math.Min(insertIndex, _cards.Count));
            _cards.InsertRange(insertIndex, moved);
            NextIndex = insertIndex;
            FillDealt();
            Revision++;
        }

        internal void DealIfEmpty()
        {
            if (_dealt.Count == 0 && _cards.Count > 0) Deal();
        }

        private void Deal()
        {
            _dealt.Clear();
            ConsolidateItemStacks();
            Group++;
            Revision++;
            FillDealt();
            // 到尾时保留尾后游标；如果轮换前获得新牌，先读新增的尾牌，再回到开头。
        }

        private void FillDealt()
        {
            for (int i = 0; i < Math.Min(GroupSize, _cards.Count); i++)
            {
                if (NextIndex == _cards.Count) NextIndex = 0;
                _dealt.Add(_cards[NextIndex++]);
            }
        }

        /// <summary>轮换前从牌头合并同键物品；购买造成的扩展手牌只保留到本轮换。</summary>
        private void ConsolidateItemStacks()
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                var target = _cards[i];
                if (target.IsUnit) continue;
                for (int j = i + 1; j < _cards.Count;)
                {
                    if (!SameStack(target, _cards[j])) { j++; continue; }
                    target.count += _cards[j].count;
                    RemoveAt(j);
                }
            }
        }

        internal HandCard FindDealt(int instanceId, int group)
        {
            if (instanceId <= 0 || Group != group) return null;
            foreach (var card in _dealt)
                if (card.instanceId == instanceId) return card;
            return null;
        }

        internal bool Play(HandCard card, bool consume)
        {
            if (card == null || !_dealt.Contains(card)) return false;
            if (consume)
            {
                // 所有物品堆每次只消耗 1 个；仍有剩余时保留槽位等待下一轮发牌。
                if (!card.IsUnit && card.count > 1)
                {
                    card.count--;
                    Revision++;
                }
                else RemoveAt(_cards.IndexOf(card));
            }
            Deal();
            return true;
        }

        /// <summary>
        /// 购买 1 个待购物品且不轮换。待购堆大于 1 时，原堆留在当前手牌，
        /// 已购实例插入原槽后一位并加入当前手牌；下一轮换再合并同键堆。
        /// </summary>
        internal bool MarkPurchased(HandCard card)
        {
            if (card == null || !_cards.Contains(card) || !_dealt.Contains(card)
                || !card.IsProduced || card.count < 1) return false;
            if (card.count == 1)
            {
                card.source = (int)HandCardSource.PurchasedFreeDeploy;
                Revision++;
                return true;
            }

            int cardIndex = _cards.IndexOf(card);
            int dealtIndex = _dealt.IndexOf(card);
            card.count--;
            var purchased = new HandCard(card.AsCardId(), 1, HandCardSource.PurchasedFreeDeploy)
            {
                durability = card.durability,
                instanceId = ++_lastInstanceId,
            };
            int insertIndex = cardIndex + 1;
            _cards.Insert(insertIndex, purchased);
            _dealt.Insert(dealtIndex + 1, purchased);
            if (insertIndex <= NextIndex) NextIndex++;
            Revision++;
            return true;
        }

        /// <summary>按权威 tick 补齐炼金次数；满池不存溢出次数。</summary>
        internal void AdvanceAlchemy(int tick)
        {
            if (tick < 0) return;
            if (AlchemyCharges >= MaxAlchemyCharges)
            {
                if (NextAlchemyChargeTick == 0) return;
                NextAlchemyChargeTick = 0;
                Revision++;
                return;
            }
            if (NextAlchemyChargeTick <= 0)
            {
                NextAlchemyChargeTick = tick + BattleSimState.AlchemyChargeIntervalTicks;
                Revision++;
                return;
            }
            if (tick < NextAlchemyChargeTick) return;
            int elapsed = (tick - NextAlchemyChargeTick) / BattleSimState.AlchemyChargeIntervalTicks + 1;
            AlchemyCharges = Math.Min(MaxAlchemyCharges, AlchemyCharges + elapsed);
            NextAlchemyChargeTick = AlchemyCharges >= MaxAlchemyCharges
                ? 0 : NextAlchemyChargeTick + elapsed * BattleSimState.AlchemyChargeIntervalTicks;
            Revision++;
        }

        internal bool Alchemize(HandCard card, int tick)
        {
            AdvanceAlchemy(tick);
            if (AlchemyCharges <= 0) return false;
            bool wasFull = AlchemyCharges == MaxAlchemyCharges;
            if (!Play(card, consume: true)) return false;
            AlchemyCharges--;
            if (wasFull || NextAlchemyChargeTick <= 0)
                NextAlchemyChargeTick = tick + BattleSimState.AlchemyChargeIntervalTicks;
            Revision++;
            return true;
        }

        internal bool RemoveMaterial(CardId id, int count, int durability, HandCardSource source, int instanceId)
        {
            if (count < 0) return false;
            if (count == 0) return true;
            bool Matches(HandCard card) => !_dealt.Contains(card) && card.AsCardId() == id && card.durability == durability
                && (source == HandCardSource.Unspecified || card.Source == source)
                && (instanceId == 0 || card.instanceId == instanceId);
            int available = 0;
            foreach (var card in _cards)
            {
                if (!Matches(card)) continue;
                available += card.count;
                if (available >= count) break;
            }
            if (available < count) return false;
            for (int i = 0; count > 0 && i < _cards.Count;)
            {
                var card = _cards[i];
                if (!Matches(card)) { i++; continue; }
                int taken = Math.Min(count, card.count);
                card.count -= taken;
                count -= taken;
                Revision++;
                if (card.count == 0) RemoveAt(i);
                else i++;
            }
            return true;
        }

        private void RemoveAt(int index)
        {
            _dealt.Remove(_cards[index]);
            _cards.RemoveAt(index);
            if (index < NextIndex) NextIndex--;
            Revision++;
        }

        internal bool Reorder(int instanceId, int targetId)
        {
            if (instanceId == targetId || instanceId <= 0 || targetId <= 0) return false;
            int from = _cards.FindIndex(card => card.instanceId == instanceId);
            int to = _cards.FindIndex(card => card.instanceId == targetId);
            if (from < 0 || to < 0) return false;
            var moved = _cards[from];
            _cards.RemoveAt(from);
            _cards.Insert(to, moved);
            // 牌带位置不变，当前牌继续引用原实例；新顺序只影响下一次发牌。
            Revision++;
            return true;
        }

        internal BattleDeckState Capture()
        {
            var state = new BattleDeckState { group = Group, nextIndex = NextIndex,
                lastInstanceId = _lastInstanceId, alchemyReadyTick = NextAlchemyChargeTick,
                alchemyCharges = AlchemyCharges, nextAlchemyChargeTick = NextAlchemyChargeTick,
                alchemyChargeStateVersion = 1, staminaSpentTowardActionCard = StaminaSpentTowardActionCard,
                actionCardStateVersion = 1, firstDeployedUnits = new List<int>(FirstDeployedUnits) };
            foreach (var policy in ActionPolicies.OrderBy(p => p.Key))
                state.actionPolicies.Add(new ActionPolicyState
                {
                    unitName = policy.Key, burstPriority = policy.Value.burst,
                    defensePriority = policy.Value.defense, followUnitId = policy.Value.follow,
                    routeX = policy.Value.routeX, routeZ = policy.Value.routeZ, routeEnabled = policy.Value.routeEnabled,
                });
            foreach (var card in _cards) state.cards.Add(card.Clone());
            foreach (var card in _dealt) state.dealtIds.Add(card.instanceId);
            return state;
        }

        internal static bool TryRestore(BattleDeckState state, out BattleCardBelt belt)
        {
            belt = null;
            if (state?.cards == null || state.dealtIds == null || state.group < 0 || state.alchemyReadyTick < 0
                || state.lastInstanceId < 0 || state.nextIndex < 0 || state.nextIndex > state.cards.Count
                || state.dealtIds.Count > state.cards.Count || (state.dealtIds.Count != 0 && state.group == 0)) return false;
            bool modernCharges = state.alchemyChargeStateVersion > 0;
            int charges = modernCharges ? state.alchemyCharges : InitialAlchemyCharges;
            int nextCharge = modernCharges ? state.nextAlchemyChargeTick
                : state.alchemyReadyTick > 0 ? state.alchemyReadyTick : BattleSimState.AlchemyChargeIntervalTicks;
            if (modernCharges && (charges < 0 || charges > MaxAlchemyCharges || nextCharge < 0
                || (charges == MaxAlchemyCharges && nextCharge != 0)
                || (charges < MaxAlchemyCharges && nextCharge <= 0))) return false;
            var restored = new BattleCardBelt { Group = state.group, NextIndex = state.nextIndex,
                _lastInstanceId = state.lastInstanceId, AlchemyCharges = charges, NextAlchemyChargeTick = nextCharge,
                StaminaSpentTowardActionCard = state.actionCardStateVersion > 0 ? state.staminaSpentTowardActionCard : 0 };
            if (state.actionCardStateVersion > 0)
            {
                if (restored.StaminaSpentTowardActionCard < 0 || restored.StaminaSpentTowardActionCard >= 200
                    || state.firstDeployedUnits == null) return false;
                foreach (int deployed in state.firstDeployedUnits)
                    if (deployed <= 0 || restored.FirstDeployedUnits.Contains(deployed)) return false;
                    else restored.FirstDeployedUnits.Add(deployed);
                restored.FirstDeployedUnits.Sort();
                if (state.actionPolicies == null) return false;
                foreach (var policy in state.actionPolicies)
                {
                    if (policy == null || policy.unitName <= 0 || restored.ActionPolicies.ContainsKey(policy.unitName)
                        || (policy.burstPriority != 0 && policy.burstPriority != 1)
                        || (policy.defensePriority != 0 && policy.defensePriority != 1)
                        || (policy.routeEnabled && (policy.routeX < 0 || policy.routeX >= 20
                            || policy.routeZ < 0 || policy.routeZ >= 20))) return false;
                    restored.ActionPolicies.Add(policy.unitName,
                        (policy.burstPriority, policy.defensePriority, policy.followUnitId,
                            policy.routeX, policy.routeZ, policy.routeEnabled));
                }
            }
            var byId = new Dictionary<int, HandCard>();
            foreach (var entry in state.cards)
            {
                // 物品允许叠（count≥1）；单位始终是单实例，物品不得使用角色无限来源。
                if (entry == null || entry.count < 1 || entry.instanceId <= 0 || entry.instanceId > state.lastInstanceId
                    || entry.value <= 0 || entry.durability < 0
                    || (entry.cardType != (int)CardType.Item && entry.cardType != (int)CardType.Unit)
                    || (entry.IsUnit && entry.count != 1)
                    || (!entry.IsUnit && entry.Source == HandCardSource.InitialInfinite)
                    || entry.source < (int)HandCardSource.Regular || entry.source > (int)HandCardSource.Constellation
                    || (entry.Source == HandCardSource.Action && entry.actionSkillId <= 0)
                    || (entry.Source == HandCardSource.Constellation && entry.actionSkillId <= 0)
                    || byId.ContainsKey(entry.instanceId)) return false;
                var card = entry.Clone();
                byId.Add(card.instanceId, card);
                restored._cards.Add(card);
            }
            foreach (int id in state.dealtIds)
            {
                if (!byId.TryGetValue(id, out var card) || restored._dealt.Contains(card)) return false;
                restored._dealt.Add(card);
            }
            belt = restored;
            return true;
        }

        internal int AddToHash(int hash)
        {
            unchecked
            {
                hash = hash * 31 + _lastInstanceId;
                hash = hash * 31 + Group;
                hash = hash * 31 + NextIndex;
                hash = hash * 31 + AlchemyCharges;
                hash = hash * 31 + NextAlchemyChargeTick;
                hash = hash * 31 + StaminaSpentTowardActionCard;
                hash = hash * 31 + FirstDeployedUnits.Count;
                foreach (int unit in FirstDeployedUnits) hash = hash * 31 + unit;
                foreach (var policy in ActionPolicies.OrderBy(p => p.Key))
                {
                    hash = hash * 31 + policy.Key;
                    hash = hash * 31 + policy.Value.burst;
                    hash = hash * 31 + policy.Value.defense;
                    hash = hash * 31 + policy.Value.routeX;
                    hash = hash * 31 + policy.Value.routeZ;
                    hash = hash * 31 + (policy.Value.routeEnabled ? 1 : 0);
                    if (policy.Value.follow == null) hash = hash * 31;
                    else foreach (char c in policy.Value.follow) hash = hash * 31 + c;
                }
                hash = hash * 31 + _cards.Count;
                foreach (var card in _cards)
                {
                    hash = hash * 31 + card.instanceId;
                    hash = hash * 31 + card.cardType;
                    hash = hash * 31 + card.value;
                    hash = hash * 31 + card.count;
                    hash = hash * 31 + card.durability;
                    hash = hash * 31 + card.source;
                    hash = hash * 31 + card.actionSkillId;
                    hash = hash * 31 + card.actionOwnerUnit;
                    hash = hash * 31 + card.actionKind;
                    hash = hash * 31 + card.actionTargetX;
                    hash = hash * 31 + card.actionTargetZ;
                    hash = hash * 31 + card.actionPrefersBurst;
                    hash = hash * 31 + card.actionPrefersDefense;
                    hash = hash * 31 + (card.actionTargetSet ? 1 : 0);
                    string targetUnitId = string.IsNullOrEmpty(card.actionTargetUnitId) ? null : card.actionTargetUnitId;
                    hash = hash * 31 + (targetUnitId == null ? 0 : 1);
                    if (targetUnitId == null) hash = hash * 31;
                    else foreach (char c in targetUnitId) hash = hash * 31 + c;
                }
                hash = hash * 31 + _dealt.Count;
                foreach (var card in _dealt) hash = hash * 31 + card.instanceId;
                return hash;
            }
        }
    }
}
