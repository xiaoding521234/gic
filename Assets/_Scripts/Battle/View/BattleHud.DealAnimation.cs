using System.Collections;
using System.Collections.Generic;
using GIC.Data;
using GIC.UI;
using UnityEngine;
using UnityEngine.UI;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private RectTransform DealEffectsLayer()
        {
            if (_dealFx == null)
            {
                _dealFx = StretchOverlay(CanvasRect, "DealEffects");
                _dealFx.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            }
            _dealFx.SetAsLastSibling();
            if (DeckBackpackOpen) _deckBackdrop.SetAsLastSibling();
            return _dealFx;
        }

        private void RetireHandCards(bool rotated)
        {
            int order = 0;
            foreach (var slot in _handCardSlots)
            {
                if (slot.rt == null) continue;
                slot.group.blocksRaycasts = false;
                slot.group.interactable = false;
                if (!rotated || slot.instanceId == _burnedInstance || !slot.rt.gameObject.activeInHierarchy
                    || !isActiveAndEnabled)
                {
                    slot.rt.gameObject.SetActive(false);
                    Destroy(slot.rt.gameObject);
                    continue;
                }
                slot.hover?.Suspend();
                slot.rt.SetParent(DealEffectsLayer(), true);
                bool played = slot.instanceId == _playedInstance;
                StartCoroutine(RetireFloatingCardToBottomCenter(slot.rt, slot.group, played ? 0f : order++ * 0.022f));
            }
            _burnedInstance = 0;
            _playedInstance = 0;
        }

        /// <summary>轮换退场：卡从原位飞向画布底部中间并缩小淡出（手牌与商店共用）。</summary>
        private IEnumerator RetireFloatingCardToBottomCenter(RectTransform rt, CanvasGroup group, float delay)
        {
            if (rt == null) yield break;
            if (group == null) group = rt.GetComponent<CanvasGroup>();
            if (group == null) group = rt.gameObject.AddComponent<CanvasGroup>();
            var layer = DealEffectsLayer();
            Vector3 from = rt.localPosition;
            Vector3 fromScale = rt.localScale;
            float alpha = group.alpha;
            Vector3 to = new Vector3(0f, -layer.rect.height * 0.5f - 40f, from.z);
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            const float dur = 0.30f;
            for (float time = 0f; time < dur && rt != null; time += Time.unscaledDeltaTime)
            {
                float t = Mathf.Clamp01(time / dur);
                float ease = Mathf.SmoothStep(0f, 1f, t);
                rt.localPosition = new Vector3(
                    Mathf.Lerp(from.x, to.x, ease),
                    Mathf.Lerp(from.y, to.y, t * t),
                    from.z);
                rt.localScale = fromScale * Mathf.Lerp(1f, 0.42f, ease);
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, 9f, ease));
                group.alpha = alpha * (1f - Mathf.Clamp01((t - 0.32f) / 0.68f));
                yield return null;
            }
            if (rt != null) Destroy(rt.gameObject);
        }

        private void PlayDeckArrival(int gained)
        {
            if (!isActiveAndEnabled || DeckBackpackOpen) return;
            var label = DeckText(_deckButton.transform, "ArrivedInDeck", new Vector2(0, 71), new Vector2(120, 35), 25);
            label.text = "+" + gained;
            StartCoroutine(DeckArrivalRoutine(label));
        }

        private IEnumerator DeckArrivalRoutine(TMPro.TMP_Text label)
        {
            for (float time = 0; time < 0.64f && label != null; time += Time.unscaledDeltaTime)
            {
                float t = time / 0.64f;
                label.rectTransform.anchoredPosition = new Vector2(0, 71f + 40f * EaseOut(t));
                label.color = Color.Lerp(DealJade, new Color(DealJade.r, DealJade.g, DealJade.b, 0f), t * t);
                yield return null;
            }
            if (label != null) Destroy(label.gameObject);
        }

        /// <summary>轮换入场：预告卡飞入手牌槽；无对应预告（开局/新获得）则从底部中间飞入。</summary>
        private void AnimateIncomingDeal(Dictionary<string, PreviewFlight> previewFlights)
        {
            if (!isActiveAndEnabled || _handCardSlots.Count == 0) return;
            int count = _handCardSlots.Count;
            for (int i = 0; i < count; i++)
            {
                var slot = _handCardSlots[i];
                if (previewFlights != null && previewFlights.TryGetValue(slot.key, out var flight))
                    StartCoroutine(FlyHandCardInFromWorld(slot, i, count, flight.worldCenter, flight.localScale,
                        i * 0.028f, false));
                else
                    StartCoroutine(FlyHandCardInFromWorld(slot, i, count, CanvasBottomCenterWorld(), 0.5f,
                        i * 0.05f, true));
            }
            UiSfx.Play(UiSfxKind.PageSwitch, 0.30f);
        }

        /// <summary>手牌入场飞行（购买获得/轮换预告飞入/开局从底部中间飞入共用）。</summary>
        private IEnumerator FlyHandCardInFromWorld(HandCardSlot slot, int index, int count, Vector3 startWorldCenter,
            float startLocalScale, float delay, bool fadeIn)
        {
            var rt = slot?.rt;
            if (rt == null || _handContent == null) yield break;
            slot.dealing = true;
            slot.group.blocksRaycasts = false;
            slot.group.alpha = fadeIn ? 0f : 1f;
            float toScale = Mathf.Max(0.01f, slot.baseScale.x);
            float fromScale = Mathf.Clamp(startLocalScale, 0.05f, toScale);
            Vector2 targetAP = new Vector2(HandSlotX(index, count), -手牌行顶距);
            Vector3 local = _handContent.InverseTransformPoint(startWorldCenter);
            Vector2 startCenter = new Vector2(local.x, local.y);
            Vector2 targetCenter = targetAP + new Vector2(0f, -HandCardNativeHeight * 0.5f * toScale);
            rt.localRotation = Quaternion.identity;
            rt.localScale = new Vector3(fromScale, fromScale, 1f);
            rt.anchoredPosition = startCenter + new Vector2(0f, HandCardNativeHeight * 0.5f * fromScale);
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            const float dur = 0.34f;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
            {
                if (rt == null || rt.parent != _handContent) yield break;
                float e = EaseOut(Mathf.Clamp01(t / dur));
                float s = Mathf.Lerp(fromScale, toScale, e);
                Vector2 center = Vector2.Lerp(startCenter, targetCenter, e);
                center.y += Mathf.Sin(e * Mathf.PI) * 12f;
                rt.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = center + new Vector2(0f, HandCardNativeHeight * 0.5f * s);
                if (fadeIn) slot.group.alpha = e;
                yield return null;
            }
            if (rt == null || rt.parent != _handContent) yield break;
            rt.anchoredPosition = targetAP;
            rt.localScale = slot.baseScale;
            slot.group.alpha = 1f;
            slot.group.blocksRaycasts = true;
            slot.dealing = false;
            RefreshHandCardPlayStates();
        }

        /// <summary>非轮换重建（购买扩充/获得卡）：已有手牌从旧位置平滑让位到新槽位，新卡从来源飞入。</summary>
        private void AnimateHandRekey(Dictionary<string, Vector3> oldWorldPositions, PendingPurchaseFlight pendingPurchase, int count)
        {
            bool anyMoved = false;
            for (int i = 0; i < _handCardSlots.Count; i++)
            {
                var slot = _handCardSlots[i];
                if (slot.rt == null) continue;
                Vector2 target = new Vector2(HandSlotX(i, count), -手牌行顶距);
                if (oldWorldPositions != null && oldWorldPositions.TryGetValue(slot.key, out var oldWorld))
                {
                    // 手牌槽宽变化会移动内容中心：按世界位置换算回新内容局部坐标，保证卡从原屏幕位置平滑让位。
                    Vector3 local = _handContent.InverseTransformPoint(oldWorld);
                    slot.rt.anchoredPosition = new Vector2(local.x, local.y);
                    if (((Vector2)slot.rt.anchoredPosition - target).sqrMagnitude > 0.01f) anyMoved = true;
                    continue;
                }
                if (pendingPurchase != null && pendingPurchase.isUnit == slot.isUnit
                    && pendingPurchase.value == slot.unitValue)
                {
                    StartCoroutine(FlyHandCardInFromWorld(slot, i, count, pendingPurchase.worldCenter,
                        pendingPurchase.localScale, 0f, false));
                }
                else
                {
                    StartCoroutine(FlyHandCardInFromWorld(slot, i, count, CanvasBottomCenterWorld(),
                        0.5f, 0f, true));
                }
            }
            if (anyMoved) _handSlotsNeedSettle = true;
        }

        private void PlayAlchemyAnimation(HandCardSlot slot)
        {
            if (_alchemyTarget == null || !isActiveAndEnabled) return;
            var layer = DealEffectsLayer();
            var id = new CardId(slot.isUnit ? CardType.Unit : CardType.Item, slot.unitValue);
            int reward = BattleSimState.AlchemyMoraFor(id, _unitConfig, _itemConfig);
            var origin = layer.InverseTransformPoint(slot.rt.TransformPoint(slot.rt.rect.center));
            var furnace = layer.InverseTransformPoint(_alchemySeal.rectTransform.TransformPoint(_alchemySeal.rectTransform.rect.center));
            float scale = Mathf.Abs(slot.rt.lossyScale.x / layer.lossyScale.x);
            StartCoroutine(FlyAndBurn(id, origin, furnace, scale, reward, slot.source == (int)HandCardSource.PurchasedFreeDeploy));
        }

        private IEnumerator FlyAndBurn(CardId id, Vector3 origin, Vector3 furnace, float baseScale, int reward, bool prepaid)
        {
            var actor = DeckRect(DealEffectsLayer(), "AlchemyFlight", DealCenter, origin, new Vector2(160f, 240f));
            var clip = DeckRect(actor, "BurnMask", new Vector2(0.5f, 1f), Vector2.zero, actor.sizeDelta);
            clip.pivot = new Vector2(0.5f, 1f);
            clip.gameObject.AddComponent<RectMask2D>();
            var card = BuildDeckCardArt(clip, id, prepaid, 1f);
            if (card == null) { Destroy(actor.gameObject); yield break; }
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
            card.anchoredPosition = new Vector2(0, -120);
            var cinders = DeckArt(DeckRect(actor, "Cinders", DealCenter, Vector2.zero, new Vector2(335, 330)),
                BattleDeckArt.Style.Combustion, DealGold);
            var tint = card.GetComponent<CanvasGroup>();
            if (tint == null) tint = card.gameObject.AddComponent<CanvasGroup>();
            Vector3 end = furnace + new Vector3(0, 92, 0);
            UiSfx.Play(UiSfxKind.Pickup, 0.40f);
            for (float elapsed = 0; elapsed < 0.34f; elapsed += Time.unscaledDeltaTime)
            {
                float t = EaseOut(elapsed / 0.34f);
                actor.localPosition = Vector3.Lerp(origin, end, t) + Vector3.up * (76f * Mathf.Sin(t * Mathf.PI));
                actor.localScale = Vector3.one * Mathf.Lerp(baseScale, 0.68f, t);
                actor.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * Mathf.PI) * -19f);
                yield return null;
            }
            actor.localPosition = end;
            actor.localRotation = Quaternion.identity;
            UiSfx.Play(UiSfxKind.HeavyConfirm, 0.44f);
            for (float elapsed = 0; elapsed < 0.90f; elapsed += Time.unscaledDeltaTime)
            {
                float p = Mathf.Clamp01(elapsed / 0.63f);
                float ash = Mathf.InverseLerp(0.52f, 0.9f, elapsed);
                clip.sizeDelta = new Vector2(160f, 240f * (1f - p));
                if (p >= 0.99f) card.gameObject.SetActive(false);
                tint.alpha = Mathf.Lerp(1f, 0.73f, p);
                cinders.Pose(p, ash);
                yield return null;
            }
            Destroy(actor.gameObject);
            StartCoroutine(AlchemyPayout(furnace, reward));
        }

        private IEnumerator AlchemyPayout(Vector3 from, int reward)
        {
            var layer = DealEffectsLayer();
            var chip = DeckRect(layer, "AlchemyMoraPayout", DealCenter, from, new Vector2(126, 48));
            DeckArt(chip, BattleDeckArt.Style.Plate, DealGold);
            var group = chip.gameObject.AddComponent<CanvasGroup>();
            var icon = DeckRect(chip, "Mora", DealCenter, new Vector2(-37, 0), new Vector2(34, 34)).gameObject.AddComponent<Image>();
            icon.raycastTarget = false;
            icon.sprite = _itemConfig?.GetItemData(ItemName.Mora)?.GetIcon(0);
            icon.enabled = icon.sprite != null;
            var label = DeckText(chip, "Gained", new Vector2(icon.enabled ? 15 : 0, 0), new Vector2(80, 46), 29);
            label.text = "+" + reward;
            label.color = DealGold;
            UiSfx.Play(UiSfxKind.ItemGet, 0.48f);
            Vector3 to = _myMoraChip != null ? layer.InverseTransformPoint(_myMoraChip.transform.position) : from + Vector3.up * 155;
            for (float elapsed = 0; elapsed < 0.69f; elapsed += Time.unscaledDeltaTime)
            {
                float lift = EaseOut(elapsed / 0.23f);
                float trail = Mathf.InverseLerp(0.30f, 0.69f, elapsed);
                chip.localPosition = Vector3.Lerp(from + Vector3.up * 115f * lift, to, trail * trail);
                chip.localScale = Vector3.one * Mathf.Lerp(0.8f + 0.2f * lift, 0.23f, trail);
                group.alpha = Mathf.Clamp01(1.22f - trail * 1.2f);
                yield return null;
            }
            Destroy(chip.gameObject);
        }
    }
}
