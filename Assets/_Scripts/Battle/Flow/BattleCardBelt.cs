using System;
using System.Collections.Generic;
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
        internal IReadOnlyList<HandCard> Materials
        {
            get
            {
                if (_materialRevision == Revision) return _materials;
                _materialRevision = Revision;
                _materials.Clear();
                foreach (var card in _cards)
                    if (!card.IsUnit && !_dealt.Contains(card)) _materials.Add(card);
                return _materials;
            }
        }
        internal int NextIndex { get; private set; }
        internal int Group { get; private set; }
        internal int Revision { get; private set; }
        internal int AlchemyReadyTick { get; private set; }

        internal void Append(CardId id, int count, int durability, HandCardSource source)
        {
            for (int i = 0; i < count; i++)
                _cards.Add(new HandCard(id, 1, source) { durability = durability, instanceId = ++_lastInstanceId });
            Revision++;
        }

        internal void DealIfEmpty()
        {
            if (_dealt.Count == 0 && _cards.Count > 0) Deal();
        }

        private void Deal()
        {
            _dealt.Clear();
            Group++;
            Revision++;
            for (int i = 0; i < Math.Min(GroupSize, _cards.Count); i++)
            {
                if (NextIndex == _cards.Count) NextIndex = 0;
                _dealt.Add(_cards[NextIndex++]);
            }
            // 到尾时保留尾后游标；如果轮换前获得新牌，先读新增的尾牌，再回到开头。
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
            if (consume) RemoveAt(_cards.IndexOf(card));
            Deal();
            return true;
        }

        internal bool Alchemize(HandCard card, int tick, int cooldownTicks)
        {
            if (tick < AlchemyReadyTick || !Play(card, consume: true)) return false;
            AlchemyReadyTick = tick + cooldownTicks;
            return true;
        }

        internal bool RemoveMaterial(CardId id, int count, int durability, HandCardSource source, int instanceId)
        {
            bool Matches(HandCard card) => !_dealt.Contains(card) && card.AsCardId() == id && card.durability == durability
                && (source == HandCardSource.Unspecified || card.Source == source)
                && (instanceId == 0 || card.instanceId == instanceId);
            int matched = 0;
            foreach (var card in _cards)
                if (Matches(card) && ++matched == count) break;
            if (matched < count) return false;
            for (int i = 0; count > 0 && i < _cards.Count;)
            {
                if (!Matches(_cards[i])) { i++; continue; }
                RemoveAt(i);
                count--;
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
                lastInstanceId = _lastInstanceId, alchemyReadyTick = AlchemyReadyTick };
            foreach (var card in _cards) state.cards.Add(card.Clone());
            foreach (var card in _dealt) state.dealtIds.Add(card.instanceId);
            return state;
        }

        internal static bool TryRestore(BattleDeckState state, out BattleCardBelt belt)
        {
            belt = null;
            if (state?.cards == null || state.dealtIds == null || state.group < 0 || state.alchemyReadyTick < 0
                || state.lastInstanceId < 0 || state.nextIndex < 0 || state.nextIndex > state.cards.Count
                || state.dealtIds.Count > GroupSize || (state.dealtIds.Count != 0 && state.group == 0)) return false;
            var restored = new BattleCardBelt { Group = state.group, NextIndex = state.nextIndex,
                _lastInstanceId = state.lastInstanceId, AlchemyReadyTick = state.alchemyReadyTick };
            var byId = new Dictionary<int, HandCard>();
            foreach (var entry in state.cards)
            {
                if (entry == null || entry.count != 1 || entry.instanceId <= 0 || entry.instanceId > state.lastInstanceId
                    || entry.value <= 0 || entry.IsCurrency || entry.durability < 0
                    || (entry.cardType != (int)CardType.Item && entry.cardType != (int)CardType.Unit)
                    || entry.source < (int)HandCardSource.Regular || entry.source > (int)HandCardSource.PurchasedFreeDeploy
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
                hash = hash * 31 + AlchemyReadyTick;
                hash = hash * 31 + _cards.Count;
                foreach (var card in _cards)
                {
                    hash = hash * 31 + card.instanceId;
                    hash = hash * 31 + card.cardType;
                    hash = hash * 31 + card.value;
                    hash = hash * 31 + card.durability;
                    hash = hash * 31 + card.source;
                }
                hash = hash * 31 + _dealt.Count;
                foreach (var card in _dealt) hash = hash * 31 + card.instanceId;
                return hash;
            }
        }
    }
}
