using System.Collections;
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
                StartCoroutine(RetireDealtCard(slot, slot.instanceId == _playedInstance));
            }
            _burnedInstance = 0;
            _playedInstance = 0;
        }

        private IEnumerator RetireDealtCard(HandCardSlot slot, bool played)
        {
            Vector3 from = slot.rt.localPosition;
            Vector3 scale = slot.rt.localScale;
            float alpha = slot.group.alpha;
            for (float time = 0; time < 0.20f && slot.rt != null; time += Time.unscaledDeltaTime)
            {
                float t = time / 0.20f;
                slot.rt.localPosition = from + (played ? new Vector3(0, 58, 0) : new Vector3(88, -23, 0)) * t * t;
                slot.rt.localScale = scale * Mathf.Lerp(1f, played ? 1.10f : 0.88f, t);
                slot.rt.localRotation = Quaternion.Euler(0, 0, played ? 0f : -8f * t);
                slot.group.alpha = alpha * (1f - t);
                if (played && slot.readyFlash != null)
                    slot.readyFlash.color = new Color(1f, 0.88f, 0.45f, t * 0.75f);
                yield return null;
            }
            if (slot.rt != null) Destroy(slot.rt.gameObject);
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

        private void AnimateIncomingDeal()
        {
            if (!isActiveAndEnabled || _handCardSlots.Count == 0) return;
            for (int i = 0; i < _handCardSlots.Count; i++)
                StartCoroutine(DealCardIn(_handCardSlots[i], i * 0.068f));
            UiSfx.Play(UiSfxKind.PageSwitch, 0.30f);
        }

        private IEnumerator DealCardIn(HandCardSlot slot, float delay)
        {
            Vector2 target = slot.rt.anchoredPosition;
            slot.dealing = true;
            slot.group.blocksRaycasts = false;
            slot.group.alpha = 0;
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            for (float time = 0; time < 0.28f; time += Time.unscaledDeltaTime)
            {
                if (slot.rt == null || slot.rt.parent != _handContent) yield break;
                float t = EaseOut(time / 0.28f);
                slot.rt.anchoredPosition = target + new Vector2(-86f, -33f) * (1f - t);
                slot.rt.localScale = slot.baseScale * Mathf.Lerp(0.92f, 1f, t);
                slot.group.alpha = t;
                yield return null;
            }
            if (slot.rt == null || slot.rt.parent != _handContent) yield break;
            slot.rt.anchoredPosition = target;
            slot.rt.localScale = slot.baseScale;
            slot.group.blocksRaycasts = true;
            slot.dealing = false;
            RefreshHandCardPlayStates();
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
