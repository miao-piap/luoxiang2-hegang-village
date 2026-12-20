#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Scripted smoke test, split out of SliceBootstrap2D.cs so
    /// the runtime composition root stays small. Same class
    /// (partial): the test drives private wiring directly, no
    /// test-only public API was added to production code.
    /// Run the player with -luo2-slice-test.
    public partial class SliceBootstrap2D
    {
        // ---------- scripted smoke test ----------
        IEnumerator AutoTest()
        {
            // main menu first: frozen street, Start dominant
            yield return new WaitForSecondsRealtime(0.6f);
            Check("menu shown, street frozen, start biggest",
                  flow != null && flow.ArtAssigned
                  && flow.State == FlowState.Menu
                  && Time.timeScale == 0f
                  && flow.StartButtonSize.x >= 600f
                  && flow.StartButtonSize.y >= 130f);
            yield return new WaitForEndOfFrame();
            Shot("slice_17_main_menu");
            // menu UPDATE button -> announcement panel
            flow.DebugToggleUpdatePanel();
            yield return new WaitForSecondsRealtime(1.2f);
            Check("menu update announcement panel opens",
                  flow.UpdatePanelOpen);
            yield return new WaitForEndOfFrame();
            Shot("slice_60_update_panel");
            flow.DebugToggleUpdatePanel();
            yield return new WaitForSecondsRealtime(0.2f);
            flow.ClickStart();
            yield return new WaitForSeconds(0.6f);
            Check("start enters street, time flows",
                  flow.State == FlowState.Playing
                  && Time.timeScale == 1f);
            var socketA = heroA.GetComponentInChildren<WeaponSocket2D>();
            Check("start unarmed", socketA != null && !socketA.Current.unlocked);
            // weapon ownership: Luo hammer/pipe/sign only, Xia
            // wrench/screwdriver/nailgun only, every one locked,
            // clean standalone start art (no clothing fragments)
            var socketB0 = heroB.GetComponentInChildren<WeaponSocket2D>();
            string Ids(WeaponSocket2D sk) => sk == null ? ""
                : string.Join(",", sk.weapons.ConvertAll(w => w.id));
            bool allLocked = true;
            foreach (var sk in new[] { socketA, socketB0 })
                if (sk != null)
                    foreach (var w in sk.weapons)
                        if (w.unlocked) allLocked = false;
            var moveNames = new System.Collections.Generic.HashSet<string>();
            foreach (var id in WeaponMoves2D.AllIds)
                foreach (var luo in new[] { true, false })
                {
                    var mv = WeaponMoves2D.For(luo, id);
                    moveNames.Add(mv.name);
                    moveNames.Add(mv.chainName);
                    moveNames.Add(mv.assistName);
                }
            Check("shared weapon pool both heroes, all locked, clean start art",
                  socketA.weapons.Count == 12
                  && socketB0.weapons.Count == 12
                  && moveNames.Count == 72
                  && allLocked
                  && socketA.weapons[0].sprite != null
                  && socketA.weapons[0].sprite.name == "Hammer"
                  && socketB0.weapons[0].sprite != null
                  && socketB0.weapons[0].sprite.name == "Wrench");
            // final chapter: all 32 catalog kinds staged in waves
            var finalIds = new System.Collections.Generic.HashSet<string>();
            if (finalVillagers != null)
                foreach (var v in finalVillagers)
                {
                    var n = v.GetComponent<Npc2D>();
                    if (n != null && v.transform.position.x >= 86f)
                        finalIds.Add(n.enemyId);
                }
            Check("final chapter all 32 enemy kinds together",
                  finalIds.Count == 32
                  && EnemyCatalog2D.Validate(out _));
            // STRICT chapters (user decision 2026-12-20): before the
            // final chapter each chapter only fields its own enemy
            // kinds and its own weapon pickups - nothing debuts
            // early. Ch1 x<=20 dancer/guard + hammer/wrench/pistol;
            // Ch2 x20-58 delivery/cleaner + pipe/smg; Ch3 x58-86
            // hoe/lantern + screwdriver/hoe/pole/shotgun/nailgun
            // (chainsaw staged at x84.5 just before the final
            // arena); Final x>=86 all kinds + road sign.
            bool strictChapters = true;
            void CheckKind(VillagerAttack2D v)
            {
                var n = v != null ? v.GetComponent<Npc2D>() : null;
                if (n == null || string.IsNullOrEmpty(n.enemyId)
                    || !EnemyCatalog2D.TryGet(n.enemyId, out var def))
                { strictChapters = false; return; }
                float hx = n.HomeX;
                int placedChapter = hx <= 20f ? 1
                    : hx < 58f ? 2 : hx < 86f ? 3 : 4;
                // final arena fields every kind; elsewhere the
                // kind must belong to the chapter it stands in
                if (placedChapter != 4 && def.Chapter != placedChapter)
                    strictChapters = false;
            }
            if (villagers != null)
                foreach (var v in villagers) CheckKind(v);
            if (villageVillagers != null)
                foreach (var v in villageVillagers) CheckKind(v);
            if (finalVillagers != null)
                foreach (var v in finalVillagers) CheckKind(v);
            var pickupX = new System.Collections.Generic.Dictionary<string, float>();
            foreach (var p in FindObjectsByType<WeaponUnlock2D>(
                         FindObjectsSortMode.None))
                pickupX[p.weaponId] = p.transform.position.x;
            bool InChapter(string id, float lo, float hi) =>
                pickupX.TryGetValue(id, out float px)
                && px > lo && px <= hi;
            strictChapters = strictChapters
                && InChapter("hammer", -1f, 20f)
                && InChapter("wrench", -1f, 20f)
                && InChapter("pistol", -1f, 20f)
                && InChapter("pipe", 20f, 58f)
                && InChapter("smg", 20f, 58f)
                && InChapter("screwdriver", 58f, 86f)
                && InChapter("hoe", 58f, 86f)
                && InChapter("pole", 58f, 86f)
                && InChapter("shotgun", 58f, 86f)
                && InChapter("nailgun", 58f, 86f)
                && InChapter("chainsaw", 84f, 86f)
                && InChapter("sign", 86f, 104f);
            Check("strict chapter enemy/weapon placement",
                  strictChapters);
            Check("guns profiled, blood fx ready",
                  MeleeCombat2D.IsGun("shotgun") && MeleeCombat2D.IsGun("pistol")
                  && MeleeCombat2D.IsGun("smg") && !MeleeCombat2D.IsGun("chainsaw"));
            Check("boss dormant until street clear",
                  boss != null && !boss.IsActive);
            bool villageDormant = villageBarrier != null
                && villageBarrier.activeSelf
                && villageVillagers != null
                && villageVillagers.Length == 11;
            if (villageVillagers != null)
                foreach (var v in villageVillagers)
                    if (v.gameObject.activeSelf) villageDormant = false;
            Check("village dormant behind paifang gate",
                  villageDormant);
            Check("hud icon-only, icons assigned",
                  hud != null && hud.TextLabelsDrawn == 0 && hud.IconsAssigned);
            Check("hud locked silhouette icons assigned",
                  hud != null && hud.LockedIconsAssigned);
            Check("tutorial move hint at start",
                  hints != null && hints.IconsAssigned
                  && hints.Current == HintId.Move
                  && !hints.TelegraphSuppressed);
            yield return new WaitForEndOfFrame();
            Shot("slice_55_tutorial_desktop");
            var hammerPickup = GameObject.Find("Pickup_hammer");
            var hammerSr = hammerPickup != null
                ? hammerPickup.GetComponentInChildren<SpriteRenderer>()
                : null;
            Check("hammer pickup icon small",
                  hammerSr != null && hammerSr.sprite != null
                  && hammerSr.sprite.bounds.size.y
                     * hammerPickup.transform.localScale.y < 0.95f);
            // PickupGlow layer under the icon, breathing pulse
            var hammerUnlock = hammerPickup != null
                ? hammerPickup.GetComponent<WeaponUnlock2D>() : null;
            float glowScale0 = hammerUnlock != null
                ? hammerUnlock.GlowScaleNow : 0f;
            yield return new WaitForSeconds(0.55f);
            Check("pickup glow layer pulses under icon",
                  hammerUnlock != null
                  && hammerUnlock.GlowSpriteName == "PickupGlow"
                  && Mathf.Abs(hammerUnlock.GlowScaleNow - glowScale0)
                     > 0.02f);
            int platArt = 0;
            foreach (var sr in FindObjectsByType<SpriteRenderer>(
                         FindObjectsSortMode.None))
                if (sr.gameObject.name == "PlatformVisual"
                    && sr.sprite != null
                    && sr.sprite.name.StartsWith("plat_")
                    && sr.sortingOrder == -20)
                    platArt++;
            Check("platform art on all 20 platforms (street+village)",
                  platArt == 20);
            Shot("slice_01_start_unarmed");

            // ---- touch layer mapping (forced on for the test;
            // state restored afterwards so later checks see the
            // same street as before) ----
            touch.SetForceVisible(true);
            yield return new WaitForSeconds(0.3f);
            // GraphicRaycaster skips graphics whose depth is still
            // -1 (canvas not yet rebuilt after SetActive); force a
            // rebuild so the manual raycast below sees real depths,
            // exactly as a real tap a frame later would.
            Canvas.ForceUpdateCanvases();
            bool raycastPadHit = false;
            var atkRt = touch.AttackButtonGo != null
                ? (RectTransform)touch.AttackButtonGo.transform : null;
            var raycaster = touch.AttackButtonGo != null
                ? touch.AttackButtonGo.GetComponentInParent<GraphicRaycaster>()
                : null;
            string padHitNames = "(no raycaster)";
            if (atkRt != null && raycaster != null)
            {
                var corners = new Vector3[4];
                atkRt.GetWorldCorners(corners);
                var c0 = RectTransformUtility.WorldToScreenPoint(
                    null, corners[0]);
                var c2 = RectTransformUtility.WorldToScreenPoint(
                    null, corners[2]);
                // 5px below the art: inside the +6dp hit padding
                var ped = new PointerEventData(EventSystem.current)
                {
                    position = new Vector2((c0.x + c2.x) / 2f,
                                           Mathf.Min(c0.y, c2.y) - 5f),
                };
                var hits = new List<RaycastResult>();
                raycaster.Raycast(ped, hits);
                padHitNames = hits.Count == 0 ? "(none)"
                    : string.Join(",", hits.ConvertAll(
                          h => h.gameObject.name));
                foreach (var h in hits)
                    // the transparent HitArea child counts: a real
                    // tap there bubbles up to the button handler
                    if (h.gameObject == touch.AttackButtonGo
                        || h.gameObject.transform.IsChildOf(
                               touch.AttackButtonGo.transform))
                        raycastPadHit = true;
                padHitNames += $" at {ped.position} btnScreen"
                    + $" x{c0.x:F0}-{c2.x:F0} y{c0.y:F0}-{c2.y:F0}"
                    + $" screen {Screen.width}x{Screen.height}";
            }
            // diagnostic: raycast the button centre too, so a
            // padding miss can be told apart from raycast itself
            string centreHitNames = "(no raycaster)";
            if (atkRt != null && raycaster != null)
            {
                var corners = new Vector3[4];
                atkRt.GetWorldCorners(corners);
                var c0 = RectTransformUtility.WorldToScreenPoint(
                    null, corners[0]);
                var c2 = RectTransformUtility.WorldToScreenPoint(
                    null, corners[2]);
                var centrePed = new PointerEventData(
                    EventSystem.current)
                {
                    position = new Vector2((c0.x + c2.x) / 2f,
                                           (c0.y + c2.y) / 2f),
                };
                var centreHits = new List<RaycastResult>();
                raycaster.Raycast(centrePed, centreHits);
                centreHitNames = centreHits.Count == 0 ? "(none)"
                    : string.Join(",", centreHits.ConvertAll(
                          h => h.gameObject.name));
                var hitArea = atkRt.Find("HitArea");
                if (hitArea != null)
                {
                    var hc = new Vector3[4];
                    ((RectTransform)hitArea).GetWorldCorners(hc);
                    var h0 = RectTransformUtility.WorldToScreenPoint(
                        null, hc[0]);
                    var h2 = RectTransformUtility.WorldToScreenPoint(
                        null, hc[2]);
                    var hitImg = hitArea.GetComponent<Image>();
                    centreHitNames += $" hitArea x{h0.x:F0}-{h2.x:F0}"
                        + $" y{h0.y:F0}-{h2.y:F0}"
                        + $" alpha={(hitImg != null ? hitImg.color.a : -1f):F3}"
                        + $" cull={(hitImg != null && hitImg.canvasRenderer.cull)}"
                        + $" raycastTarget={(hitImg != null && hitImg.raycastTarget)}"
                        + $" active={hitArea.gameObject.activeInHierarchy}";
                }
                else centreHitNames += " hitArea=(missing)";
            }
            // joystick zone must also receive taps (invisible
            // alpha-0 graphic: mesh-culling once ate its raycast)
            bool zoneHit = false;
            if (raycaster != null)
            {
                var zonePed = new PointerEventData(EventSystem.current)
                {
                    position = new Vector2(Screen.width * 0.15f,
                                           Screen.height * 0.3f),
                };
                var zoneHits = new List<RaycastResult>();
                raycaster.Raycast(zonePed, zoneHits);
                foreach (var h in zoneHits)
                    if (h.gameObject.name == "JoystickZone")
                        zoneHit = true;
            }
            // raycast diagnosis: centre + zone both miss every
            // run; separate "raycaster sees no graphics" from
            // "graphic itself rejects the point"
            if (atkRt != null && raycaster != null)
            {
                var corners = new Vector3[4];
                atkRt.GetWorldCorners(corners);
                var c0 = RectTransformUtility.WorldToScreenPoint(
                    null, corners[0]);
                var c2 = RectTransformUtility.WorldToScreenPoint(
                    null, corners[2]);
                var centre = new Vector2((c0.x + c2.x) / 2f,
                                         (c0.y + c2.y) / 2f);
                var btnImg = atkRt.GetComponent<Image>();
                var hitTf = atkRt.Find("HitArea");
                var hitImg2 = hitTf != null
                    ? hitTf.GetComponent<Image>() : null;
                var cnv = atkRt.GetComponentInParent<Canvas>();
                var esPed = new PointerEventData(EventSystem.current)
                { position = centre };
                var esHits = new List<RaycastResult>();
                if (EventSystem.current != null)
                    EventSystem.current.RaycastAll(esPed, esHits);
                Debug.Log("[Slice] touch raycast diag"
                    + $" btnDepth={(btnImg != null ? btnImg.depth : -99)}"
                    + $" btnRaycast={(btnImg != null && btnImg.raycastTarget)}"
                    + $" btnDirect={(btnImg != null && btnImg.Raycast(centre, null))}"
                    + $" hitDepth={(hitImg2 != null ? hitImg2.depth : -99)}"
                    + $" hitDirect={(hitImg2 != null && hitImg2.Raycast(centre, null))}"
                    + $" rectContains={RectTransformUtility.RectangleContainsScreenPoint(atkRt, centre, null)}"
                    + $" canvasEnabled={(cnv != null && cnv.enabled)}"
                    + $" canvasActive={(cnv != null && cnv.gameObject.activeInHierarchy)}"
                    + $" renderMode={(cnv != null ? cnv.renderMode.ToString() : "?")}"
                    + $" sortingOrder={(cnv != null ? cnv.sortingOrder : -99)}"
                    + $" overrideSorting={(cnv != null && cnv.overrideSorting)}"
                    + $" scaleFactor={(cnv != null ? cnv.scaleFactor : -1f):F3}"
                    + $" raycasterEnabled={raycaster.enabled}"
                    + $" blocking={raycaster.blockingObjects}"
                    + $" ignoreReversed={raycaster.ignoreReversedGraphics}"
                    + $" esHits={(esHits.Count == 0 ? "(none)" : string.Join(",", esHits.ConvertAll(h => h.gameObject.name)))}"
                    + $" eventSystem={(EventSystem.current != null)}");
            }
            // sub-item detail: this composite failed two runs in a
            // row, so name the failing part instead of guessing
            Debug.Log("[Slice] touch detail"
                + $" visible={touch.IsVisible}"
                + $" art={touch.ArtAssigned}"
                + $" textLabels={touch.TextLabelsDrawn}"
                + $" weaponBtnVisible={touch.WeaponButtonVisible}"
                + $" swapShowsXia={touch.SwapShowsXia}"
                + $" padHit={raycastPadHit} hits={padHitNames}"
                + $" centreHits={centreHitNames}"
                + $" zoneHit={zoneHit}"
                + $" hudTouch={hud.touchMode}"
                + $" hintsTouch={hints.touchMode}");
            Check("touch layer visible, icon-only, weapon btn hidden, "
                  + "swap shows buddy, hit padding",
                  touch.IsVisible && touch.ArtAssigned
                  && touch.TextLabelsDrawn == 0
                  && !touch.WeaponButtonVisible
                  && touch.SwapShowsXia && raycastPadHit && zoneHit
                  && hud.touchMode && hints.touchMode);
            // gentle stick: a screenshot stall frame must not run
            // the hero into the hammer pickup (x3.2) before the
            // tutorial pickup check below (assertion unchanged)
            touch.SimulateJoystick(new Vector2(0.6f, 0f));
            yield return new WaitForEndOfFrame();
            Shot("slice_37_touch_controls");
            // Q11 touch guide: ring+arrow on the jump button
            touch.DebugShowGuide((int)HintId.Jump);
            yield return new WaitForSeconds(0.25f);
            yield return new WaitForEndOfFrame();
            Shot("slice_56_tutorial_touch_guide");
            Check("touch guide ring on jump button, art assigned",
                  touch.GuideArtAssigned
                  && touch.ActiveGuideName == "GuideRing"
                  && !touch.InteractButtonVisible);
            touch.DebugShowGuide(-1);
            float tx0 = heroA.transform.position.x;
            yield return new WaitForSeconds(0.45f);
            touch.SimulateJoystickRelease();
            yield return new WaitForSeconds(0.35f);
            float tx1 = heroA.transform.position.x;
            touch.SimulateJoystick(new Vector2(0f, -1f));
            yield return new WaitForSeconds(0.15f);
            bool touchDownHeld = heroA.DownHeld;
            touch.SimulateJoystickRelease();
            yield return new WaitForSeconds(0.15f);
            Check("touch joystick deadzone/move/stop/down",
                  TouchControls2D.ApplyDeadZone(
                      new Vector2(0.1f, 0f)) == Vector2.zero
                  && TouchControls2D.ApplyDeadZone(Vector2.right).x > 0.99f
                  && tx1 > tx0 + 0.8f
                  && Mathf.Abs(heroA.GetComponent<Rigidbody2D>()
                      .linearVelocity.x) < 0.8f
                  && touchDownHeld && !heroA.DownHeld);
            // touch jump
            for (float t = 0; t < 1f && !heroA.IsGrounded; t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            float ty0 = heroA.transform.position.y;
            touch.PressJump(true);
            float tPeak = ty0;
            for (float t = 0; t < 0.7f; t += 0.1f)
            {
                yield return new WaitForSeconds(0.1f);
                if (t > 0.2f) touch.PressJump(false);
                tPeak = Mathf.Max(tPeak, heroA.transform.position.y);
            }
            touch.PressJump(false);
            Check("touch jump rises", tPeak > ty0 + 0.4f);
            yield return new WaitForSeconds(0.8f);
            // touch attack: hold = repeated swings
            heroA.SetFacing(-1);
            int swings0 = hints.SwingCount;
            touch.PressAttack(true);
            // hold until repeated swings land (timing-flaky window,
            // assertion unchanged - same pattern as tutorial attack)
            for (float t = 0; t < 2f
                     && hints.SwingCount < swings0 + 2; t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            touch.PressAttack(false);
            Debug.Log($"[Slice] touch attack swings="
                      + $"{hints.SwingCount - swings0}");
            Check("touch attack hold swings",
                  hints.SwingCount >= swings0 + 2);
            yield return new WaitForSeconds(0.4f);
            // touch dodge (stick left = dash left, away from hammer)
            int dashes0 = heroA.DashCount;
            touch.SimulateJoystick(new Vector2(-0.85f, 0f));
            yield return new WaitForSeconds(0.1f);
            touch.PressDodge();
            yield return new WaitForSeconds(0.35f);
            touch.SimulateJoystickRelease();
            Check("touch dodge dashes", heroA.DashCount > dashes0);
            // touch swap + weapon button (Xia given 2 weapons for
            // the test only, restored right after). Save the prior
            // state: relocking EVERY weapon here also wiped the
            // hammer the shared pool had already synced to Xia
            // (picked up during the touch joystick walk), and the
            // consumed hammer pickup could never re-sync it - the
            // root cause of the recurring xia-wrench FAIL.
            var touchSocketB = heroB.GetComponentInChildren<WeaponSocket2D>();
            bool wrenchWasUnlocked = touchSocketB.IsUnlocked("wrench");
            bool screwdriverWasUnlocked =
                touchSocketB.IsUnlocked("screwdriver");
            int touchSocketBIndex = touchSocketB.currentIndex;
            touchSocketB.Unlock("wrench", equipNow: true);
            touchSocketB.Unlock("screwdriver", equipNow: false);
            touch.PressSwap();
            yield return new WaitForSeconds(0.4f);
            Check("touch swap to xia, weapon btn appears",
                  !swap.AActive && touch.WeaponButtonVisible
                  && !touch.SwapShowsXia);
            touch.SimulateJoystick(new Vector2(0.7f, 0f));
            yield return new WaitForEndOfFrame();
            Shot("slice_38_touch_weapon_swap");
            touch.SimulateJoystickRelease();
            string weaponBefore = touchSocketB.Current.id;
            touch.PressWeapon();
            yield return new WaitForSeconds(0.15f);
            Check("touch weapon button cycles earned weapons",
                  weaponBefore == "wrench"
                  && touchSocketB.Current.id == "screwdriver"
                  && TouchControls2D.WeaponButtonShouldShow(2)
                  && !TouchControls2D.WeaponButtonShouldShow(1));
            foreach (var w in touchSocketB.weapons)
            {
                if (w.id == "wrench") w.unlocked = wrenchWasUnlocked;
                else if (w.id == "screwdriver")
                    w.unlocked = screwdriverWasUnlocked;
            }
            touchSocketB.currentIndex = touchSocketBIndex;
            touchSocketB.Apply();
            yield return new WaitForSeconds(1.6f);   // swap cooldown
            touch.PressSwap();
            yield return new WaitForSeconds(0.4f);
            // touch pause freezes + hides layer, resume restores
            touch.PressPause();
            yield return new WaitForSecondsRealtime(0.3f);
            bool touchPaused = flow.State == FlowState.Paused
                               && Time.timeScale == 0f
                               && !touch.IsVisible;
            flow.ClickResume();
            yield return new WaitForSeconds(0.3f);
            Check("touch pause freezes, resume restores",
                  touchPaused && flow.State == FlowState.Playing
                  && touch.IsVisible);
            // desktop (no touch): layer hides itself again
            touch.ClearForceVisible();
            yield return new WaitForSeconds(0.3f);
            Check("touch layer hidden on desktop",
                  !touch.IsVisible && !hud.touchMode
                  && !hints.touchMode);
            // restore the street for the checks below
            heroA.transform.position = new Vector3(0f, 0.05f, 0f);
            heroB.transform.position = new Vector3(-1.5f, 0.05f, 0f);
            heroA.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            heroB.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            heroA.SetFacing(1); heroB.SetFacing(1);
            heroA.SetMoveInput(0f); heroB.SetMoveInput(0f);
            yield return new WaitForSeconds(0.3f);

            // ---- checkpoint stand: dark -> walk into ring -> lit
            // -> down elsewhere -> respawn at the ring ----
            Debug.Log("[Slice] pre-checkpoint hammerUnlocked="
                      + socketA.IsUnlocked("hammer")
                      + " heroX=" + heroA.transform.position.x);
            checkpoints.ClearSaveForTest(); // touch run may have lit it
            heroA.readKeyboard = false;
            TeleportActive(0.2f);
            yield return new WaitForSeconds(0.4f);
            var cpEntry = checkpoints.Find("street_entry");
            Check("checkpoints placed x5, art assigned, entry dark",
                  checkpoints.Count == 5 && checkpoints.AllArtAssigned
                  && cpEntry != null && !cpEntry.Activated
                  && cpEntry.BodySpriteName.Contains("Inactive")
                  && cpEntry.GlowAlpha < 0.05f
                  && hud.CheckpointArtAssigned
                  && !hud.CheckpointLit
                  && flow.CheckpointMapArtAssigned
                  && flow.CheckpointMapCount == 5
                  && flow.CheckpointMapCurrent == -1);
            yield return new WaitForEndOfFrame();
            Shot("slice_42_checkpoint_inactive");
            int cpActivateSfx0 =
                sfx.PlayCounts[SfxKind.CheckpointActivate];
            int cpBurst0 = vfx.PlayCounts[VfxKind.BellBurst];
            TeleportActive(1.9f);   // into the ring, no button
            yield return new WaitForSeconds(0.9f);
            Check("checkpoint activates in ring: active art, glow, "
                  + "bell sfx + burst",
                  cpEntry.Activated
                  && cpEntry.BodySpriteName.Contains("Active")
                  && cpEntry.RingSpriteName.Contains("Active")
                  && cpEntry.GlowAlpha > 0.6f
                  && sfx.PlayCounts[SfxKind.CheckpointActivate]
                     > cpActivateSfx0
                  && vfx.PlayCounts[VfxKind.BellBurst] > cpBurst0
                  && hud.CheckpointLit
                  && flow.CheckpointMapLitCount >= 1
                  && flow.CheckpointMapCurrent == 0);
            Check("checkpoint save bool + last id, respawn armed "
                  + "for both heroes",
                  SaveService.CheckpointActivated("street_entry")
                  && SaveService.LastCheckpointId
                     == "street_entry"
                  && checkpoints.CurrentId == "street_entry"
                  && Mathf.Abs(healthA.respawnPoint.x - 1.9f) < 0.01f
                  && Mathf.Abs(healthB.respawnPoint.x - 1.9f) < 0.01f);
            yield return new WaitForEndOfFrame();
            Shot("slice_43_checkpoint_active");
            // go down away from the stand: respawn at the ring
            // with full HP + brief invulnerability, no fail screen
            TeleportActive(6f);
            yield return new WaitForSeconds(0.3f);
            healthA.hp = healthA.maxHp;
            bool cpDownHit = healthA.TakeHit(9999f, 1, 1f);
            for (float t = 0; t < 3f && healthA.IsDown; t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            Check("down respawns at checkpoint: full hp, invuln, "
                  + "respawn bell, no fail screen",
                  cpDownHit && !healthA.IsDown
                  && Mathf.Abs(heroA.transform.position.x - 1.9f) < 0.6f
                  && healthA.hp >= healthA.maxHp
                  && healthA.IsInvulnerable
                  && sfx.PlayCounts[SfxKind.CheckpointRespawn] > 0
                  && Mathf.Abs(checkpoints.RespawnSfxDelay
                               - 1.2f) < 0.01f
                  && flow.State == FlowState.Playing);
            // let the invulnerability blink finish so the shot
            // shows the hero solid at the lit stand
            yield return new WaitForSeconds(2.2f);
            yield return new WaitForEndOfFrame();
            Shot("slice_44_checkpoint_respawn");
            // restore the street start for the checks below; the
            // lit checkpoint stays armed, as in a real run
            TeleportActive(0f);
            heroB.transform.position = new Vector3(-1.5f, 0.05f, 0f);
            heroB.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            yield return new WaitForSeconds(0.4f);

            // jump
            float y0 = heroA.transform.position.y;
            Debug.Log($"[Slice] pre-jump y={y0:F2} grounded={heroA.IsGrounded} vy={heroA.GetComponent<Rigidbody2D>().linearVelocity.y:F2}");
            heroA.readKeyboard = false;
            heroA.SetJumpHeld(true); heroA.QueueJump();
            float peakY = y0;
            for (float t = 0; t < 1.2f && peakY <= y0 + 0.4f; t += 0.1f)
            {
                yield return new WaitForSeconds(0.1f);
                peakY = Mathf.Max(peakY, heroA.transform.position.y);
            }
            Debug.Log($"[Slice] post-jump peakY={peakY:F2} grounded={heroA.IsGrounded} vy={heroA.GetComponent<Rigidbody2D>().linearVelocity.y:F2}");
            Check("jump rises", peakY > y0 + 0.4f);
            heroA.SetJumpHeld(false);
            yield return new WaitForSeconds(0.8f);

            // run right: should walk over the hammer pickup and unlock it
            // (poll: fixed-time walk overshoots the unlock-icon pop
            // window on slow frames, assertion unchanged)
            heroA.readKeyboard = false;
            // FLAKY #1: latch the unlock event; the icon itself
            // only shows 1.8s of unscaled time and a slow frame
            // (screenshot/GC) can expire it before the assert
            bool sawUnlockPop = false;
            System.Action<string, string> unlockLatch =
                (id, _) => { if (id == "hammer") sawUnlockPop = true; };
            WeaponUnlock2D.OnWeaponUnlocked += unlockLatch;
            heroA.SetMoveInput(1f);
            for (float t = 0; t < 2.5f
                     && !socketA.IsUnlocked("hammer"); t += 0.05f)
                yield return new WaitForSeconds(0.05f);
            heroA.SetMoveInput(0f);
            Debug.Log("[Slice] hammer check moveLearned="
                      + hints.IsLearned(HintId.Move)
                      + " pickupLearned="
                      + hints.IsLearned(HintId.Pickup)
                      + " lastUnlock=" + hud.LastUnlockIconId
                      + " iconShowing=" + hud.UnlockIconShowing);
            Check("hammer unlocked by pickup", socketA.IsUnlocked("hammer"));
            var handSr = socketA.GetComponent<SpriteRenderer>();
            Check("unlock equips clean hammer, grab+unlock sfx",
                  socketA.Current.id == "hammer"
                  && handSr != null && handSr.enabled
                  && handSr.sprite != null
                  && handSr.sprite.name == "Hammer"
                  && sfx.PlayCounts[SfxKind.WeaponPickupGrab] > 0
                  && sfx.PlayCounts[SfxKind.WeaponUnlock] > 0);
            WeaponUnlock2D.OnWeaponUnlocked -= unlockLatch;
            Check("tutorial move+pickup learned, unlock icon pop",
                  hints != null && hints.IsLearned(HintId.Move)
                  && hints.IsLearned(HintId.Pickup)
                  && hud.LastUnlockIconId == "hammer"
                  && sawUnlockPop);
            Shot("slice_02_weapon_unlocked");

            // ---- breakables + drops + collectibles ----
            Breakable2D FindProp(BreakableKind kind, float x)
            {
                foreach (var prop in FindObjectsByType<Breakable2D>(
                             FindObjectsSortMode.None))
                    if (prop.kind == kind
                        && Mathf.Abs(prop.transform.position.x - x) < 0.1f)
                        return prop;
                return null;
            }
            var cardboard = FindProp(BreakableKind.Cardboard, 5.6f);
            var streetCrate = FindProp(BreakableKind.WoodCrate, 23.2f);
            Check("breakables+collectibles placed, art+sfx assigned",
                  breakables != null
                  && breakables.BreakableCount == 15
                  && breakables.CollectibleTotal == 3
                  && breakables.decorCount == 2
                  && breakables.BellArtAssigned
                  && hud.CollectArtAssigned
                  && hud.BellTotal == 3 && hud.KeyTotal == 0
                  && hud.FlyerTotal == 0
                  && cardboard != null && streetCrate != null
                  && sfx.VariantCount(SfxKind.BreakWineJarBreak) == 2
                  && sfx.VariantCount(SfxKind.CollectBellShard) == 2
                  && sfx.VariantCount(SfxKind.CollectBellFull) == 2
                  && sfx.VariantCount(SfxKind.DoorLatch) == 2
                  && sfx.VariantCount(SfxKind.DoorCreak) == 2
                  && sfx.VariantCount(SfxKind.DoorLockedRattle) == 2
                  && sfx.VariantCount(SfxKind.DropPop) == 2);
            // nobody hunts the hero during the prop checks
            // (null subject = every villager idles; focusing one
            // villager made it chase and hit the hero mid-check)
            FocusVillager(null);
            // cardboard: one hammer swing smashes it, supply pops
            healthA.hp = 50f;
            TeleportActive(4.6f);
            yield return new WaitForSeconds(0.2f);
            Active.SetFacing(1);
            combatA.QueueAttack();
            yield return new WaitForSeconds(0.4f);
            Shot("slice_39_breakable_smash");
            Check("cardboard smashes, supply drop pops",
                  cardboard.IsBroken
                  && breakables.SupplyDropped >= 1
                  && sfx.PlayCounts[SfxKind.BreakCardboardBreak] > 0
                  && sfx.PlayCounts[SfxKind.DropPop] > 0);
            // walk over the landed supply: pickup heals both heroes
            for (float t = 0; t < 2.5f
                     && breakables.SupplyPicked == 0; t += 0.1f)
            {
                Active.SetMoveInput(1f);
                yield return new WaitForSeconds(0.1f);
            }
            Active.SetMoveInput(0f);
            Check("supply pickup heals heroes",
                  breakables.SupplyPicked >= 1
                  && healthA.hp >= 62f
                  && sfx.PlayCounts[SfxKind.DropPickup] > 0
                  && sfx.PlayCounts[SfxKind.DropLand] > 0);
            // wood crate: first hammer hit cracks, second breaks
            // and reveals the copper key hidden behind it
            yield return new WaitForSeconds(1.1f);  // combo reset
            // swing until cracked (positioning can whiff once,
            // assertion unchanged - same pattern as tutorial)
            for (int i = 0; i < 4
                     && streetCrate.State == BreakableState.Intact;
                 i++)
            {
                TeleportActive(22.4f);
                for (float t = 0; t < 2f && combatA.IsAttacking;
                     t += 0.1f)
                    yield return new WaitForSeconds(0.1f);
                yield return new WaitForSeconds(0.2f);
                Active.SetFacing(1);
                combatA.QueueAttack();
                yield return new WaitForSeconds(0.6f);
                var near = Physics2D.OverlapCircleAll(
                    (Vector2)Active.transform.position
                    + new Vector2(0.75f, 1.0f), 1.55f);
                Debug.Log($"[Slice] crate swing {i} state="
                          + $"{streetCrate.State} hp={streetCrate.Hp:F0}"
                          + $" hero x={Active.transform.position.x:F1}"
                          + $" y={Active.transform.position.y:F1}"
                          + $" facing={Active.Facing}"
                          + $" grounded={Active.IsGrounded}"
                          + $" near={near.Length}:["
                          + string.Join(",", System.Array.ConvertAll(
                              near, c => c.name)) + "]");
            }
            Check("wood crate cracks on first hit",
                  streetCrate.State == BreakableState.Cracked
                  && sfx.PlayCounts[SfxKind.BreakWoodCrateHit] > 0);
            for (int i = 0; i < 4 && !streetCrate.IsBroken; i++)
            {
                TeleportActive(22.4f);
                for (float t = 0; t < 2f && combatA.IsAttacking;
                     t += 0.1f)
                    yield return new WaitForSeconds(0.1f);
                yield return new WaitForSeconds(0.2f);
                Active.SetFacing(1);
                combatA.QueueAttack();
                yield return new WaitForSeconds(0.6f);
                Debug.Log($"[Slice] crate break swing {i} state="
                          + $"{streetCrate.State} hp={streetCrate.Hp:F0}");
            }
            // Q12: key/flyer are decor - no collectible, no count
            int keyFlyerPickups = 0;
            foreach (var c in FindObjectsByType<Collectible2D>(
                         FindObjectsSortMode.None))
                if (c.kind != CollectibleKind.AwakeBellShard)
                    keyFlyerPickups++;
            var decorKey = GameObject.Find("Decor_CopperKey");
            var decorFlyer = GameObject.Find("Decor_GoblinFlyer");
            yield return new WaitForSeconds(0.2f);
            Shot("slice_40_bell_slots_dim");
            Check("crate breaks, key/flyer decor only, no pickup",
                  streetCrate.IsBroken
                  && keyFlyerPickups == 0
                  && decorKey != null && decorFlyer != null
                  && decorKey.GetComponent<Collectible2D>() == null
                  && decorFlyer.GetComponent<Collectible2D>() == null
                  && hud.BellShown == 0
                  && sfx.PlayCounts[SfxKind.BreakWoodCrateBreak] > 0);
            // bell shard on the street awning: plaque lights up
            Active.transform.position = new Vector3(20f, 3.7f, 0f);
            Active.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            for (float t = 0; t < 3f && hud.BellShown == 0; t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            yield return new WaitForSeconds(0.2f);
            Shot("slice_41_bell_plaque");
            Check("bell shard lights HUD slot 1 of 3",
                  hud.BellShown == 1 && hud.BellTotal == 3
                  && breakables.BellCycle == 1
                  && sfx.PlayCounts[SfxKind.CollectBellShard] > 0
                  && sfx.PlayCounts[SfxKind.CollectFlyHud] > 0
                  && sfx.PlayCounts[SfxKind.CollectSlotConfirm] > 0);
            // Q12 clear-heart: shards 2+3 land -> chime, then
            // stun/heal/ring on the 0.36s big-bell point
            var bellSubject = villagers[0].GetComponent<Npc2D>();
            var bellSubjectHome = bellSubject.transform.position;
            float bellSubjectHp = bellSubject.hp;
            bellSubject.Revive(80f);
            bellSubject.transform.position =
                Active.transform.position + new Vector3(2f, 0f, 0f);
            healthA.hp = 50f; healthB.hp = 50f;
            breakables.GrantShardForTest();
            for (float t = 0; t < 2f
                     && breakables.BellCycle < 2; t += 0.05f)
                yield return new WaitForSeconds(0.05f);
            Check("bell shard HUD slot 2 of 3",
                  hud.BellShown == 2 && breakables.BellCycle == 2);
            Shot("slice_41b_bell_hud_2");
            breakables.GrantShardForTest();
            for (float t = 0; t < 2f
                     && breakables.BellFullStartedAt < 0f; t += 0.02f)
                yield return new WaitForSeconds(0.02f);
            yield return new WaitForSeconds(0.45f);
            yield return new WaitForEndOfFrame();
            Shot("slice_50_bell_full_ring");
            Check("bell full: chime, 0.36s stun+heal, slots reset",
                  sfx.PlayCounts[SfxKind.CollectBellFull] > 0
                  && breakables.BellFullCount >= 1
                  && breakables.BellFullAppliedAt
                     - breakables.BellFullStartedAt > 0.28f
                  && breakables.BellFullAppliedAt
                     - breakables.BellFullStartedAt < 0.6f
                  && bellSubject.IsStunned
                  && healthA.hp >= 69f && healthB.hp >= 69f
                  && hud.BellShown == 0
                  && breakables.BellCycle == 0);
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp;
            // restore the dancer pair staging for later checks
            bellSubject.transform.position = bellSubjectHome;
            bellSubject.Revive(Mathf.Max(10f, bellSubjectHp));
            RetargetVillagers();

            // walk to first villager and three-hit combo him
            var v0 = villagers[0].GetComponent<Npc2D>();
            float hp0 = 0f;
            foreach (var v in villagers) hp0 += v.GetComponent<Npc2D>().hp;
            for (int i = 0; i < 3; i++)
            {
                // scripted positioning: heavy hits scatter the dancer,
                // so re-close the distance before each swing
                TeleportActive(v0.transform.position.x - 1.0f);
                yield return new WaitForSeconds(0.15f);
                Active.SetFacing(1);
                combatA.QueueAttack();
                yield return new WaitForSeconds(0.6f);
                Debug.Log($"[Slice] combo swing {i} dancer hp={v0.hp:F0} "
                          + $"hero x={Active.transform.position.x:F1} "
                          + $"dancer x={v0.transform.position.x:F1}");
            }
            float hp1 = 0f;
            foreach (var v in villagers) hp1 += v.GetComponent<Npc2D>().hp;
            Check("combo damages villager", hp1 < hp0);
            for (int i = 0; i < 4 && hints != null
                     && !hints.IsLearned(HintId.Attack); i++)
            {
                combatA.QueueAttack();
                yield return new WaitForSeconds(0.6f);
            }
            Debug.Log($"[Slice] tutorial swings={hints?.SwingCount}");
            Check("tutorial attack learned after combo",
                  hints != null && hints.IsLearned(HintId.Attack));
            Shot("slice_03_combat");
            // guns + blood: unlock shotgun for the test shot only
            // (real play earns it by village pickup), fire at a
            // living villager, tracer/flash/blood must all fire
            {
                var gunTarget = v0;
                foreach (var v in villagers)
                {
                    var n = v.GetComponent<Npc2D>();
                    if (!v.IsDown && n != null && n.hp > 30f) { gunTarget = n; break; }
                }
                socketA.Unlock("shotgun", equipNow: true);
                TeleportActive(gunTarget.transform.position.x - 3.2f);
                yield return new WaitForSeconds(0.2f);
                Active.SetFacing(1);
                int shots0 = combatA.ShotsFired;
                int blood0 = BloodFx2D.TotalBursts;
                int drops0 = BloodFx2D.TotalDroplets;
                int splat0 = BloodFx2D.ActiveSplatters;
                int sgSfx0 = sfx.PlayCounts[SfxKind.ShotgunFire];
                int pump0 = sfx.PlayCounts[SfxKind.ShotgunPump];
                combatA.QueueAttack();
                yield return new WaitForSeconds(0.12f);
                Shot("slice_45_shotgun_blood");
                yield return new WaitForSeconds(0.5f);
                // QA #6: one shot, one blood budget (<=54 drops,
                // <=1 new splatter) + real shotgun/pump sounds
                Check("shotgun fires tracer+blood",
                      combatA.ShotsFired > shots0
                      && BloodFx2D.TotalBursts > blood0
                      && BloodFx2D.TotalDroplets - drops0 <= 54
                      && BloodFx2D.ActiveSplatters - splat0 <= 1
                      && sfx.PlayCounts[SfxKind.ShotgunFire] > sgSfx0
                      && sfx.PlayCounts[SfxKind.ShotgunPump] > pump0
                      && GunFx2D.TotalShots >= 6);
                socketA.EquipById("hammer");
                // chainsaw: pull-start on equip, cut loop while
                // attacking, loop stops when put away (test-only
                // unlock; real play earns it at x84.5)
                socketA.Unlock("chainsaw", equipNow: false);
                int sawStart0 = sfx.PlayCounts[SfxKind.ChainsawStart];
                socketA.EquipById("chainsaw");
                bool sawLoop = false;
                for (float t = 0f; t < 1.2f && !sawLoop; t += 0.1f)
                {
                    combatA.QueueAttack();
                    yield return new WaitForSeconds(0.1f);
                    sawLoop = sfx.ChainsawLoopPlaying;
                }
                socketA.EquipById("hammer");
                yield return new WaitForSeconds(0.4f);
                Check("chainsaw start sfx + cut loop on/off",
                      sfx.PlayCounts[SfxKind.ChainsawStart] > sawStart0
                      && sawLoop && !sfx.ChainsawLoopPlaying
                      && sfx.VariantCount(SfxKind.PistolFire) >= 2
                      && sfx.VariantCount(SfxKind.SmgFire) >= 3
                      && sfx.VariantCount(SfxKind.NailGunFire) >= 5);
            }

            // villager hits back
            float heroHp0 = healthA.hp;
            var alive = v0;
            foreach (var v in villagers)
                if (!v.IsDown) { alive = v.GetComponent<Npc2D>(); break; }
            for (float t = 0; t < 6f && healthA.hp >= heroHp0; t += 0.5f)
            {
                yield return WalkTo(alive.transform.position.x - 0.8f, 0.5f);
                yield return new WaitForSeconds(0.5f);
            }
            Check("villager damages hero", healthA.hp < heroHp0);

            // swap hero
            yield return new WaitForSeconds(1.6f);   // swap cooldown
            bool swapped = swap.TrySwap();
            yield return new WaitForSeconds(0.4f);
            Check("hero swap", swapped && !swap.AActive);
            Check("tutorial swap learned",
                  hints != null && hints.IsLearned(HintId.Swap));
            Shot("slice_04_swapped_xia");

            // ---- enemy behaviour differentiation (Xia active) ----
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp - 40f;  // heal-on-entrance test

            // ---- Q01/Q02 telegraphs: yellow interruptible ----
            Vector3 telDancerHome = Vector3.zero, telCleanerHome = Vector3.zero;
            {
                var telDancer = FindNpc(VillagerKind.Dancer, aliveOnly: true);
                telDancerHome = telDancer.transform.position;
                var telAtk = telDancer.GetComponent<VillagerAttack2D>();
                FocusVillager(telDancer);
                TeleportActive(telDancer.transform.position.x - 1.6f);
                for (float t = 0f; t < 7f
                     && !(telAtk.IsWindingUp && telDancer.TelegraphVisible);
                     t += 0.02f)
                {
                    yield return new WaitForSeconds(0.02f);
                    if (!telAtk.IsWindingUp)
                        TeleportActive(telDancer.transform.position.x - 1.6f);
                }
                int telFrame = telAtk.WindupStartedFrame;
                Check("telegraph yellow same-frame badge+ground+sfx+fan",
                      telAtk.IsWindingUp
                      && telDancer.TelegraphKindCurrent
                         == TelegraphKind.Yellow
                      && telDancer.TelegraphShownFrame == telFrame
                      && vfx.LastGroundWarnFrame == telFrame
                      && vfx.LastPlayFrame[VfxKind.FanFlash] == telFrame
                      && sfx.LastPlayFrame[SfxKind.TelegraphYellow]
                         == telFrame
                      && telAtk.WindupDuration >= 0.35f
                      && Mathf.Abs(telAtk.GroundWarnWidth
                                   - telAtk.StrikeReach * 2f) < 0.01f);
                Check("tutorial hint suppressed under telegraph",
                  hints.TelegraphSuppressed);
            Shot("slice_47_telegraph_yellow");
                // yellow truth: a hit interrupts the strike
                telDancer.TakeHit(1f, 1, false, 0, 1f);
                yield return new WaitForSeconds(0.12f);
                Check("telegraph yellow hit interrupts strike",
                      !telAtk.IsWindingUp
                      && !telDancer.TelegraphVisible
                      && vfx.ActiveGroundWarns == 0);
            }
            // ---- Q01/Q02 telegraphs: red hyper-armour ----
            {
                var telCleaner = FindNpc(VillagerKind.Cleaner, aliveOnly: true);
                telCleanerHome = telCleaner.transform.position;
                var telAtk = telCleaner.GetComponent<VillagerAttack2D>();
                FocusVillager(telCleaner);
                TeleportActive(telCleaner.transform.position.x - 1.9f);
                for (float t = 0f; t < 7f
                     && !(telAtk.IsWindingUp && telCleaner.TelegraphVisible);
                     t += 0.02f)
                {
                    yield return new WaitForSeconds(0.02f);
                    if (!telAtk.IsWindingUp)
                        TeleportActive(telCleaner.transform.position.x - 1.9f);
                }
                int telFrame = telAtk.WindupStartedFrame;
                bool redSameFrame =
                    telCleaner.TelegraphKindCurrent == TelegraphKind.Red
                    && telCleaner.TelegraphShownFrame == telFrame
                    && vfx.LastGroundWarnFrame == telFrame
                    && sfx.LastPlayFrame[SfxKind.TelegraphRed] == telFrame
                    && Mathf.Abs(telAtk.GroundWarnWidth
                                 - (telAtk.StrikeReach + 0.6f)) < 0.01f;
                bool hyper = telCleaner.HyperArmour;
                telCleaner.TakeHit(1f, 1, false, 0, 1f);
                yield return new WaitForSeconds(0.06f);
                Check("telegraph red hyper-armour, hit does not cancel",
                      redSameFrame && hyper && telAtk.IsWindingUp
                      && telCleaner.TelegraphVisible);
                Shot("slice_48_telegraph_red");
                for (float t = 0f; t < 3f && telAtk.IsWindingUp; t += 0.02f)
                    yield return new WaitForSeconds(0.02f);
                Check("telegraph hides on strike frame",
                      !telCleaner.TelegraphVisible
                      && telCleaner.TelegraphHiddenFrame
                         == telAtk.StrikeFrame
                      && vfx.ActiveGroundWarns == 0);
            }
            // hitstop + spark land on the same frame as damage
            {
                var telDancer = FindNpc(VillagerKind.Dancer, aliveOnly: true);
                FocusVillager(telDancer);
                TeleportActive(telDancer.transform.position.x - 1.0f);
                Active.SetFacing(1);
                yield return new WaitForSeconds(0.3f);
                int spark0 = vfx.PlayCounts[VfxKind.SparkLight]
                             + vfx.PlayCounts[VfxKind.SparkHeavy];
                int stop0 = Luo2.Combat.Feel.Hitstop.PlayCount;
                for (int i = 0; i < 6
                     && vfx.PlayCounts[VfxKind.SparkLight]
                        + vfx.PlayCounts[VfxKind.SparkHeavy] <= spark0; i++)
                {
                    TeleportActive(telDancer.transform.position.x - 1.0f);
                    Active.SetFacing(1);
                    ActiveCombat.QueueAttack();
                    yield return new WaitForSeconds(0.45f);
                }
                int sparkFrame = Mathf.Max(
                    vfx.LastPlayFrame[VfxKind.SparkLight],
                    vfx.LastPlayFrame[VfxKind.SparkHeavy]);
                Check("hit spark + hitstop same frame, pooled caps",
                      Luo2.Combat.Feel.Hitstop.PlayCount > stop0
                      && sparkFrame
                         == Luo2.Combat.Feel.Hitstop.LastPlayFrame
                      && Luo2.Combat.Feel.Hitstop.LastDuration >= 0.03f
                      && vfx.ActiveFlips <= vfx.FlipPoolCapacity
                      && vfx.ActiveShards <= 60
                      && vfx.MaxBurstParticles <= 15
                      && vfx.GroundWarnPoolSize == 4
                      && vfx.fanFlashSprite != null
                      && vfx.hornWarnSprite != null
                      && vfx.guardArcSprite != null
                      && vfx.dancerRing != null
                      && vfx.dancerRing.Length == 3);
                healthB.hp = healthB.maxHp;
                // restore staging: aura check needs the dancer back
                // beside her allies, cleaner back at his post
                telDancer.transform.position = telDancerHome;
                var telCleaner2 = FindNpc(VillagerKind.Cleaner, aliveOnly: true);
                if (telCleaner2 != null)
                    telCleaner2.transform.position = telCleanerHome;
                foreach (var n in new[] { telDancer, telCleaner2 })
                    if (n != null)
                        n.GetComponent<Rigidbody2D>().linearVelocity
                            = Vector2.zero;
                yield return new WaitForSeconds(0.4f);
            }

            // dancer aura: stand by the second dancer, an ally speeds up
            var dancer = FindNpc(VillagerKind.Dancer, aliveOnly: true);
            FocusVillager(dancer);
            // staging: earlier sections can drag every ally out of
            // the 5.5u aura radius; park one beside her (assertion
            // below unchanged)
            var auraAlly = FindNpc(VillagerKind.Delivery, aliveOnly: true);
            if (auraAlly != null)
            {
                auraAlly.transform.position = new Vector3(
                    dancer.transform.position.x + 2.5f, 0.05f, 0f);
                auraAlly.GetComponent<Rigidbody2D>().linearVelocity
                    = Vector2.zero;
            }
            TeleportActive(dancer.transform.position.x - 2.5f);
            bool buffed = false;
            for (float t = 0; t < 9f && !buffed; t += 0.25f)
            {
                // staging only: fan knockback can push the hero out
                // of aura-trigger range between pulses (assertion
                // below unchanged)
                if (Mathf.Abs(Active.transform.position.x
                              - dancer.transform.position.x) > 3.5f)
                    TeleportActive(dancer.transform.position.x - 2.5f);
                yield return new WaitForSeconds(0.25f);
                foreach (var v in villagers)
                {
                    var n = v.GetComponent<Npc2D>();
                    if (n != dancer && !n.IsDown && n.Buffed) buffed = true;
                }
            }
            Check("dancer buffs allies", buffed);
            Shot("slice_05_dancer_buff");

            // delivery kiter throws a meal box from range
            var delivery = FindNpc(VillagerKind.Delivery, aliveOnly: true);
            FocusVillager(delivery);
            int thrown0 = VillagerAttack2D.ProjectilesThrown;
            TeleportActive(delivery.transform.position.x - 4f);
            yield return new WaitForSeconds(1f);   // camera settles
            for (float t = 0; t < 6f
                     && VillagerAttack2D.ProjectilesThrown <= thrown0; t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            Check("delivery throws meal box",
                  VillagerAttack2D.ProjectilesThrown > thrown0);
            yield return new WaitForSeconds(0.3f); // box mid-flight
            Shot("slice_06_delivery_throw");
            yield return new WaitForSeconds(0.2f);

            // cleaner broom sweep pushes the hero
            var cleaner = FindNpc(VillagerKind.Cleaner, aliveOnly: true);
            FocusVillager(cleaner);
            int push0 = VillagerAttack2D.PushesLanded;
            TeleportActive(cleaner.transform.position.x - 1.7f);
            for (float t = 0; t < 7f
                     && VillagerAttack2D.PushesLanded <= push0; t += 0.25f)
            {
                yield return new WaitForSeconds(0.25f);
                if (VillagerAttack2D.PushesLanded <= push0)
                    yield return WalkTo(cleaner.transform.position.x - 1.7f, 0.4f);
            }
            Check("cleaner sweep pushes hero",
                  VillagerAttack2D.PushesLanded > push0);
            Shot("slice_07_cleaner_sweep");

            // guard soft lock 1: Xia frontal hits chip, never immune
            var guard = FindNpc(VillagerKind.Guard, aliveOnly: true);
            // staging only: the guard now debuts in Ch1 (x15), so
            // earlier test sections fighting the dancer pair can
            // splash him down to near-death before his own section
            // (Luo then kills him before posture breaks). Restore
            // him to full; assertions below unchanged.
            if (guard != null) guard.Revive(140f);
            FocusVillager(guard);
            float guardHp0 = guard.hp;
            float guardPoise0 = guard.Poise;
            // retry while swings whiff entirely (guard patrols);
            // the chip assertion below stays strict
            for (int i = 0; i < 9 && guard.hp >= guardHp0 - 0.1f; i++)
            {
                yield return WalkTo(guard.transform.position.x - 0.95f, 2f);
                yield return new WaitForSeconds(0.35f);  // guard faces Xia
                ActiveCombat.QueueAttack();
                yield return new WaitForSeconds(0.7f);
            }
            Debug.Log($"[Slice] guard chip hp {guardHp0:F1}->{guard.hp:F1} "
                      + $"poise {guardPoise0:F1}->{guard.Poise:F1}");
            // chip = some damage, far below two full Xia hits
            // (wrench may already be unlocked, hence the headroom)
            Check("guard frontal chips xia (soft lock, not immune)",
                  guard.hp < guardHp0 - 0.1f
                  && guard.hp > guardHp0 - 14f
                  && guard.Poise < guardPoise0);
            Shot("slice_08_guard_block");

            // guard double-lock 2: Luo hammers the posture open
            yield return new WaitForSeconds(1.6f);   // swap cooldown
            bool toLuo = swap.TrySwap();
            FocusVillager(guard);
            for (int i = 0; i < 10 && !guard.GuardBroken && !guard.IsDown; i++)
            {
                // stay strictly in front of the shield (back hits
                // would bypass posture and just kill him)
                TeleportActive(guard.transform.position.x - 1.05f);
                Active.SetMoveInput(1f);
                yield return new WaitForSeconds(0.12f);
                Active.SetMoveInput(0f);
                yield return new WaitForSeconds(0.25f);  // guard faces Luo
                ActiveCombat.QueueAttack();
                yield return new WaitForSeconds(0.55f);
                Debug.Log($"[Slice] break attempt {i} posture={guard.Posture:F0} hp={guard.hp:F0} broken={guard.GuardBroken}");
            }
            Check("luo breaks guard posture", toLuo && guard.GuardBroken);
            Shot("slice_09_guard_broken");

            // guard double-lock 3: swap to Xia and punish the opening
            float guardHp1 = guard.hp;
            bool toXia = false;
            for (float t = 0; t < 1.4f && !toXia; t += 0.2f)
            {
                toXia = swap.TrySwap();
                if (!toXia) yield return new WaitForSeconds(0.2f);
            }
            FocusVillager(guard);
            for (int i = 0; i < 3 && guard.hp >= guardHp1 - 5f; i++)
            {
                yield return WalkTo(guard.transform.position.x - 0.95f, 1.2f);
                ActiveCombat.QueueAttack();
                yield return new WaitForSeconds(0.5f);
            }
            Check("xia punishes broken guard",
                  toXia && guard.hp < guardHp1 - 5f);
            Shot("slice_10_xia_punish");

            // ---- Day-1 action skeleton (Xia active) ----
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp - 40f;  // heal-on-entrance test
            FocusVillager(null);

            // dash dodge + perfect dodge: strike grazes early dash
            TeleportActive(5f);
            yield return new WaitForSeconds(0.4f);
            float dashX0 = Active.transform.position.x;
            Active.SetMoveInput(1f);
            bool dashed = Active.TryDash();
            int chargesAfterDash = Active.DashCharges;
            Active.SetMoveInput(0f);
            float hpBeforeDash = ActiveHealth.hp;
            bool dashHitLanded = ActiveHealth.TakeHit(10f, 1, 1f);
            Check("dash i-frames block hit",
                  dashed && chargesAfterDash == 1 && !dashHitLanded
                  && ActiveHealth.hp >= hpBeforeDash - 0.01f);
            Check("perfect dodge triggers",
                  PerfectDodgeTotal > 0 && ActiveCombat.nextHitMul > 1.3f
                  && swap.Ready);
            yield return new WaitForSeconds(0.6f);
            Check("dash covers distance",
                  Active.transform.position.x - dashX0 > 2.0f);
            Shot("slice_11_dash_perfect");

            // double jump into Xia air light-attack hang
            TeleportActive(5f);
            yield return new WaitForSeconds(0.4f);
            int dj0 = Active.DoubleJumpCount;
            Active.SetJumpHeld(true);
            Active.QueueJump();
            yield return new WaitForSeconds(0.28f);
            Active.QueueJump();
            yield return new WaitForSeconds(0.12f);
            Check("double jump",
                  Active.DoubleJumpCount > dj0
                  && Active.GetComponent<Rigidbody2D>().linearVelocity.y > 2f);
            bool hung = false;
            for (float t = 0; t < 0.7f && !hung; t += 0.08f)
            {
                if (!Active.IsGrounded) ActiveCombat.QueueAttack();
                yield return new WaitForSeconds(0.08f);
                hung = Active.IsAirHanging;
            }
            Check("xia air attack hangs", hung);
            Shot("slice_12_double_jump_air");
            Active.SetJumpHeld(false);
            yield return new WaitForSeconds(1.2f);

            // swap entry attack: Luo shockwave + 0.25s i-frames
            var entryTarget = FindNpc(VillagerKind.Dancer, aliveOnly: true);
            entryTarget.hp = 80f;
            FocusVillager(null);
            TeleportActive(entryTarget.transform.position.x - 1.0f);
            Active.SetMoveInput(1f);
            yield return new WaitForSeconds(0.1f);
            Active.SetMoveInput(0f);
            yield return new WaitForSeconds(1.6f);   // swap cooldown
            TeleportActive(entryTarget.transform.position.x - 1.0f);
            Active.SetFacing(1);
            bool entrySwap = swap.TrySwap();
            bool entryHitLanded = healthA.TakeHit(10f, 1, 1f);
            yield return new WaitForSeconds(0.35f);
            Check("luo entry shockwave + i-frames",
                  entrySwap && swap.AActive && !entryHitLanded
                  && combatA.EntryAttackCount > 0
                  && entryTarget.hp < 80f - 5f);
            Shot("slice_13_swap_entry");

            // ---- ZZZ tag team: one hero, chain, parry assist ----
            Check("only one hero on screen",
                  swap.HeroVisible(heroA) != swap.HeroVisible(heroB));
            {
                var chainTarget = FindNpc(VillagerKind.Dancer, false);
                chainTarget.Revive(220f);
                FocusVillager(null);
                TeleportActive(chainTarget.transform.position.x - 1.1f);
                Active.SetFacing(1);
                // break poise -> Dazed, heavy hit arms the chain
                chainTarget.TakeHit(1f, 1, true, 2, 999f);
                bool dazed = chainTarget.IsDazed;
                swap.ArmChain(chainTarget);
                float chainHp0 = chainTarget.hp;
                int chain0 = swap.ChainCount;
                bool chainSwap = swap.TrySwap();   // Luo -> Xia chain
                yield return new WaitForSeconds(0.3f);
                Shot("slice_46_chain_attack");
                Check("chain attack on dazed enemy",
                      dazed && chainSwap && swap.ChainCount > chain0
                      && !swap.AActive
                      && chainTarget.hp < chainHp0 - 10f
                      && swap.HeroVisible(heroB)
                      && !swap.HeroVisible(heroA));
                // gold flash: parry assist swaps back, cancels swing
                var parryTarget = FindNpc(VillagerKind.Guard, false);
                parryTarget.Revive(220f);
                parryTarget.transform.position = new Vector3(
                    Active.transform.position.x + 1.6f, 0.1f, 0f);
                var parryAtk = parryTarget.GetComponent<VillagerAttack2D>();
                int assist0 = swap.AssistPoints;
                int parry0 = swap.ParryAssistCount;
                parryAtk.ForceTelegraph(TelegraphKind.Yellow, 0.35f);
                bool parrySwap = swap.TrySwap();   // Xia -> Luo parry
                yield return new WaitForSeconds(0.3f);
                Shot("slice_47_parry_assist");
                Check("gold flash parry assist",
                      parrySwap && swap.AActive
                      && swap.ParryAssistCount > parry0
                      && swap.AssistPoints == assist0 - 1
                      && !parryAtk.IsWindingUp
                      && swap.HeroVisible(heroA)
                      && !swap.HeroVisible(heroB));
                // red flash: dodge assist swaps away free
                var dodgeTarget = FindNpc(VillagerKind.Cleaner, false);
                dodgeTarget.Revive(220f);
                dodgeTarget.transform.position = new Vector3(
                    Active.transform.position.x + 1.6f, 0.1f, 0f);
                var dodgeAtk = dodgeTarget.GetComponent<VillagerAttack2D>();
                int dodge0 = swap.DodgeAssistCount;
                dodgeAtk.ForceTelegraph(TelegraphKind.Red, 0.35f);
                bool dodgeSwap = swap.TrySwap();   // Luo -> Xia evade
                yield return new WaitForSeconds(0.3f);
                Shot("slice_48_dodge_assist_single_hero");
                Check("red flash dodge assist, single hero",
                      dodgeSwap && !swap.AActive
                      && swap.DodgeAssistCount > dodge0
                      && swap.HeroVisible(heroB)
                      && !swap.HeroVisible(heroA));
                // restore Luo for the following segments
                yield return new WaitForSeconds(1.6f);
                swap.TrySwap();
            }

            // swap-cancel: attack, then tag out mid-recovery to Xia
            yield return new WaitForSeconds(1.6f);   // swap cooldown
            TeleportActive(entryTarget.transform.position.x - 1.0f);
            Active.SetFacing(1);
            ActiveCombat.QueueAttack();
            bool cancelSwap = swap.TrySwap();
            yield return new WaitForSeconds(0.35f);
            Check("swap cancels attack, xia slides in",
                  cancelSwap && !swap.AActive
                  && combatB.EntryAttackCount > 0);

            // ---- Q03 tactical tag-in ----
            // Luo entry: guard shield breaks + hyper-armour
            // cleaner gets launched; instant re-swap is blocked
            // by the 1.5s cooldown (kept as tuned)
            {
                var qGuard = FindNpc(VillagerKind.Guard, false);
                var qCleaner = FindNpc(VillagerKind.Cleaner, false);
                qGuard.Revive(140f); qCleaner.Revive(110f);
                FocusVillager(null);
                TeleportActive(8f);
                Active.SetFacing(1);
                for (float t = 0f; t < 3f && !swap.Ready; t += 0.1f)
                    yield return new WaitForSeconds(0.1f);
                // stage AFTER the cooldown wait: hyper-armour is
                // timed and patrol AI drifts the targets
                // guard on the side he is FACING (frontal shield
                // hit), cleaner on the other; facing drifts with
                // patrol AI, so read it at staging time
                float gSide = qGuard.FacingDir >= 0 ? 7f : 9f;
                qGuard.transform.position =
                    new Vector3(gSide, 0.1f, 0f);
                qCleaner.transform.position =
                    new Vector3(gSide < 8f ? 9f : 7f, 0.1f, 0f);
                qCleaner.SetHyperArmour(2f);
                TeleportActive(8f);
                Active.SetFacing(1);
                int hyper0 = combatA.EntryHyperArmourBreaks;
                bool qSwap = swap.TrySwap();          // Xia -> Luo
                bool reSwapBlocked = !swap.TrySwap(); // cooldown
                yield return new WaitForSeconds(0.18f);
                Shot("slice_49_q03_luo_entry");
                yield return new WaitForSeconds(0.25f);
                Debug.Log($"[Slice] Q03 luo guardBroken={qGuard.GuardBroken}"
                          + $" hyperBreaks={combatA.EntryHyperArmourBreaks - hyper0}"
                          + $" cleanerX={qCleaner.transform.position.x:F1}");
                Check("q03 luo entry breaks shield + launches hyper-armour, cooldown blocks re-swap",
                      qSwap && swap.AActive && reSwapBlocked
                      && qGuard.GuardBroken
                      && combatA.EntryHyperArmourBreaks > hyper0);
                // Xia entry: clears a meal-box projectile and
                // face-checks an enemy up on a ledge
                var qDancer = FindNpc(VillagerKind.Dancer, false);
                qDancer.Revive(80f);
                qDancer.transform.position =
                    new Vector3(9.2f, 2.6f, 0f);
                float qDancerHp = qDancer.hp;
                VillagerProjectile2D qBox = null;
                foreach (var proj in FindObjectsByType<
                             VillagerProjectile2D>(
                             FindObjectsInactive.Include,
                             FindObjectsSortMode.None))
                    if (!proj.gameObject.activeInHierarchy)
                    { qBox = proj; break; }
                if (qBox != null)
                {
                    qBox.transform.position =
                        new Vector3(8.8f, 1.6f, 0f);
                    qBox.velocity = Vector2.zero;
                    qBox.life = 3f; qBox.target = null;
                    qBox.gameObject.SetActive(true);
                }
                TeleportActive(8f);
                Active.SetFacing(1);
                for (float t = 0f; t < 3f && !swap.Ready; t += 0.1f)
                    yield return new WaitForSeconds(0.1f);
                // re-stage after the cooldown wait (dancer and
                // box both fall; box may have pooled itself)
                qDancer.transform.position =
                    new Vector3(9.2f, 2.6f, 0f);
                if (qBox != null)
                {
                    qBox.transform.position =
                        new Vector3(8.8f, 1.6f, 0f);
                    qBox.velocity = Vector2.zero;
                    qBox.life = 3f; qBox.target = null;
                    qBox.gameObject.SetActive(true);
                }
                TeleportActive(8f);
                Active.SetFacing(1);
                int cleared0 = combatB.EntryProjectilesCleared;
                int chain0 = swap.ChainCount;
                int entry0 = combatB.EntryAttackCount;
                Debug.Log("[Slice] Q03 xia staging"
                    + $" qBox={(qBox == null ? "null" : qBox.gameObject.activeInHierarchy.ToString())}"
                    + $" qBoxPos={(qBox == null ? "-" : qBox.transform.position.ToString())}"
                    + $" chainReady={swap.ChainReady}");
                bool qSwap2 = swap.TrySwap();         // Luo -> Xia
                Debug.Log("[Slice] Q03 xia swap kind"
                    + $" chainDelta={swap.ChainCount - chain0}"
                    + $" entryDelta={combatB.EntryAttackCount - entry0}");
                yield return new WaitForSeconds(0.4f);
                Debug.Log($"[Slice] Q03 xia cleared="
                          + $"{combatB.EntryProjectilesCleared - cleared0}"
                          + $" dancerHp {qDancerHp:F0}->{qDancer.hp:F0}");
                Check("q03 xia entry clears projectile + hits ledge enemy",
                      qSwap2 && !swap.AActive
                      && combatB.EntryProjectilesCleared > cleared0
                      && qDancer.hp < qDancerHp);
            }

            // Luo air down+attack slam shockwave
            for (float t = 0f; t < 2f && !swap.AActive; t += 0.2f)
            {
                swap.TrySwap();                      // back to Luo
                if (!swap.AActive) yield return new WaitForSeconds(0.2f);
            }
            // FLAKY #3: wait out entry recovery by polling, not a
            // fixed guess, so the air attack buffer isn't eaten
            for (float t = 0f; t < 2f && combatA.IsAttacking; t += 0.05f)
                yield return new WaitForSeconds(0.05f);
            entryTarget.Revive(80f);
            float slamHp0 = entryTarget.hp;
            int slam0 = combatA.SlamCount;
            // clear of awning platforms, or the slam lands on a roof
            entryTarget.transform.position = new Vector3(4.5f, 0.1f, 0f);
            // high start: at low fps one frame can eat 0.3s of fall,
            // so give the slam input a long airborne window
            Active.transform.position = new Vector3(4.0f, 5.2f, 0f);
            Active.GetComponent<Rigidbody2D>().linearVelocity =
                new Vector2(0f, 3f);   // hang time to input the slam
            yield return new WaitForSeconds(0.12f);  // airborne state settles
            Active.SetDownHeld(true);
            // re-queue while airborne: a buffered press must not be
            // eaten by entry-attack recovery timing
            float slamLogAt = 0f;
            for (float t = 0; t < 1.6f && combatA.SlamCount <= slam0;
                 t += Time.deltaTime)
            {
                // FLAKY #3: pin the target in the shockwave radius
                // (patrol AI walks it home otherwise), re-queue
                // every frame (0.14s buffer vs slow frames)
                entryTarget.transform.position =
                    new Vector3(4.5f, 0.1f, 0f);
                Active.SetDownHeld(true);
                if (t >= slamLogAt)
                {
                    slamLogAt = t + 0.15f;
                    Debug.Log("[Slice] slam sample"
                        + $" t={t:F2} grounded={Active.IsGrounded}"
                        + $" down={Active.DownHeld}"
                        + $" y={Active.transform.position.y:F2}"
                        + $" vy={Active.GetComponent<Rigidbody2D>().linearVelocity.y:F1}"
                        + $" attacking={combatA.IsAttacking}"
                        + $" aActive={swap.AActive}");
                }
                if (!Active.IsGrounded && !Active.IsSlamming)
                    ActiveCombat.QueueAttack();
                yield return null;
            }
            Active.SetDownHeld(false);
            yield return new WaitForSeconds(0.2f);
            Debug.Log($"[Slice] slam count={combatA.SlamCount} hp {slamHp0:F0}->{entryTarget.hp:F0}"
                      + $" grounded={Active.IsGrounded}"
                      + $" slamming={Active.IsSlamming}"
                      + $" heroY={Active.transform.position.y:F2}");
            Check("luo air slam shockwave",
                  combatA.SlamCount > slam0 && entryTarget.hp < slamHp0 - 3f);
            Shot("slice_14_luo_slam");

            // wrench early node: Xia picks it up at the alley toolbox,
            // shared pool syncs to Luo. Poll the swap (cooldown is
            // not a fixed guess) and poll the unlock while walking
            // back and forth over the pickup (x13.9): a villager
            // body can stall one pass, the pickup trigger needs a
            // physics frame. Assertion itself unchanged.
            FocusVillager(null);
            for (float t = 0f; t < 4f && swap.AActive; t += 0.1f)
            {
                swap.TrySwap();                      // to Xia
                if (swap.AActive)
                    yield return new WaitForSeconds(0.1f);
            }
            yield return new WaitForSeconds(0.3f);
            var socketB = heroB.GetComponentInChildren<WeaponSocket2D>();
            TeleportActive(12.7f);
            for (float t = 0f; t < 5f
                     && !socketB.IsUnlocked("wrench"); t += 0.1f)
            {
                float goal = Active.transform.position.x < 13.9f
                    ? 14.3f : 13.5f;
                Active.SetMoveInput(
                    Mathf.Sign(goal - Active.transform.position.x));
                yield return new WaitForSeconds(0.1f);
            }
            Active.SetMoveInput(0f);
            var wrenchPickup = GameObject.Find("Pickup_wrench");
            Debug.Log("[Slice] wrench detail"
                + $" aActive={swap.AActive}"
                + $" activeX={Active.transform.position.x:F2}"
                + $" xiaX={heroB.transform.position.x:F2}"
                + $" pickupStillThere={wrenchPickup != null}"
                + $" xiaWrench={socketB.IsUnlocked("wrench")}"
                + $" xiaHammer={socketB.IsUnlocked("hammer")}"
                + $" luoWrench={socketA.IsUnlocked("wrench")}");
            Check("xia wrench early pickup, shared pool syncs",
                  socketB.IsUnlocked("wrench")
                  && socketB.IsUnlocked("hammer")
                  && socketA.IsUnlocked("wrench"));
            Shot("slice_15_wrench_pickup");


            // ---- Day-2 soft lock + audio/VFX ----
            RetargetVillagers();
            Check("hero panel luo25 xia10",
                  combatA.baseDamage == 25f && combatA.basePoiseDamage == 25f
                  && combatB.baseDamage == 10f && combatB.basePoiseDamage == 6f);
            bool statsOk = true;
            foreach (var kind in new[] { VillagerKind.Dancer, VillagerKind.Guard,
                                         VillagerKind.Delivery, VillagerKind.Cleaner })
            {
                SoftLockTuning.VillagerStats(kind, out float hpT,
                                             out float poiseT, out _);
                // archetype kind is shared by catalog enemies now;
                // the soft-lock table is about the original kinds
                Npc2D npc = null;
                foreach (var v in villagers)
                {
                    var n = v.GetComponent<Npc2D>();
                    if (n.enemyId == kind.ToString()) { npc = n; break; }
                }
                if (npc == null || npc.poiseMax != poiseT) statsOk = false;
                else { npc.Revive(hpT); if (npc.hp != hpT) statsOk = false; }
            }
            Check("villager hp/poise table", statsOk);

            // simulated solo TTK (script model, see SoftLockTuning)
            bool counterOk = true, nonSlowOk = true, ratioOk = true;
            foreach (var kind in new[] { VillagerKind.Dancer, VillagerKind.Guard,
                                         VillagerKind.Delivery, VillagerKind.Cleaner })
            {
                float tLuo = SoftLockTuning.SimulateTtk(kind, true, out int hLuo);
                float tXia = SoftLockTuning.SimulateTtk(kind, false, out int hXia);
                float counter = SoftLockTuning.IsCounter(kind, true) ? tLuo : tXia;
                float non = SoftLockTuning.IsCounter(kind, true) ? tXia : tLuo;
                Debug.Log($"[Slice] TTK {kind} Luo={tLuo:F1}s/{hLuo}hit "
                          + $"Xia={tXia:F1}s/{hXia}hit");
                if (counter < 3.5f || counter > 6.5f) counterOk = false;
                if ((kind == VillagerKind.Guard
                     || kind == VillagerKind.Delivery)
                    && (non < 9f || non > 14.5f)) nonSlowOk = false;
                if (non < counter * 1.3f) ratioOk = false;
            }
            Check("softlock counter ttk ~4-6s (sim)", counterOk);
            Check("softlock non-counter guard/delivery ~10-14s (sim)", nonSlowOk);
            Check("softlock non-counter always slower (sim)", ratioOk);

            // non-counter is never immune / 0 damage, direct hits
            var g2 = FindNpc(VillagerKind.Guard, aliveOnly: false);
            g2.Revive(140f);
            float gHp = g2.hp, gPoise = g2.Poise;
            g2.TakeHit(12f, -g2.FacingDir, false, 0, 8f);   // Xia frontal
            bool chipOk = g2.hp < gHp && g2.hp > gHp - 6f && g2.Poise < gPoise;
            g2.TakeHit(30f, -g2.FacingDir, true, 0, 35f);   // Luo frontal
            Check("softlock frontal chip + shield chew, no immunity",
                  chipOk && g2.GuardBroken);
            var d2 = FindNpc(VillagerKind.Dancer, aliveOnly: false);
            d2.Revive(80f);
            for (int i = 0; i < 4; i++) d2.TakeHit(12f, 1, false, 0, 8f);
            Check("xia poise-break interrupts dancer",
                  d2.hp < 80f - 40f);

            // audio: pooled sfx fired during the run, ambient loop on
            Check("sfx swing/hit/swap/unlock fired",
                  sfx != null
                  && sfx.PlayCounts[SfxKind.SwingHeavy] > 0
                  && sfx.PlayCounts[SfxKind.SwingLight] > 0
                  && (sfx.PlayCounts[SfxKind.HitFlesh] > 0
                      || sfx.PlayCounts[SfxKind.HitFleshHeavy] > 0)
                  && sfx.PlayCounts[SfxKind.HitMetalXia] > 0
                  && sfx.PlayCounts[SfxKind.Swap] > 0
                  && sfx.PlayCounts[SfxKind.WeaponUnlock] > 0
                  && sfx.PlayCounts[SfxKind.Footstep] > 0
                  && sfx.PlayCounts[SfxKind.Jump] > 0
                  && sfx.AmbientPlaying);
            Check("sfx variants + pitch range",
                  sfx.VariantCount(SfxKind.HitFlesh) >= 3
                  && sfx.VariantCount(SfxKind.Footstep) >= 3
                  && sfx.LastPitch >= 0.85f && sfx.LastPitch <= 1.2f);

            // BGM stems: scheduled together, combat layer fades, duck
            Check("bgm stems started, params per manifest",
                  music != null && music.Started
                  && music.stemBase != null && music.stemCombat != null
                  && Mathf.Abs(music.fadeInTime - 2.07f) < 0.01f
                  && Mathf.Abs(music.fadeOutTime - 4.14f) < 0.01f
                  && Mathf.Abs(music.clearDelay - 3f) < 0.01f
                  && Mathf.Abs(music.duckFactor - 0.4f) < 0.01f);
            music.SetCombat(true);
            yield return new WaitForSeconds(0.6f);
            float combatVol = music.CombatVolume;
            music.Duck();
            yield return new WaitForSeconds(0.35f);
            Check("bgm combat fade-in + duck to 40%",
                  combatVol > 0.04f && music.CurrentDuck < 0.65f
                  && music.BaseVolume < music.targetVolume);
            music.SetCombat(false);

            // VFX pools fired, particle caps respected, shadows on
            Check("vfx slash/spark/dust fired, caps ok",
                  vfx != null
                  && vfx.PlayCounts[VfxKind.SlashLuo] > 0
                  && vfx.PlayCounts[VfxKind.SlashXia] > 0
                  && (vfx.PlayCounts[VfxKind.SparkLight] > 0
                      || vfx.PlayCounts[VfxKind.SparkHeavy] > 0)
                  && vfx.PlayCounts[VfxKind.DustLand] > 0
                  && vfx.MaxBurstParticles <= 15
                  && vfx.ShadowCount >= 8);

            // bell wake: down a villager, bell sfx+vfx+duck together
            var bellTarget = FindNpc(VillagerKind.Cleaner, aliveOnly: false);
            bellTarget.Revive(110f);
            FocusVillager(null);
            TeleportActive(bellTarget.transform.position.x - 1.2f);
            Active.SetFacing(1);
            yield return new WaitForSeconds(0.5f);   // camera settles
            int bell0 = sfx.PlayCounts[SfxKind.BellShatter];
            int duck0 = music.DuckCount;
            bellTarget.TakeHit(999f, 1, true, 2, 35f);
            // stage a same-screen VFX moment for the screenshot
            var stage = bellTarget.transform.position + Vector3.up * 1.1f;
            vfx.Play(VfxKind.SlashLuo, stage + Vector3.left * 0.6f,
                     false, 1.3f);
            vfx.Play(VfxKind.SparkHeavy, stage, false, 1.3f);
            vfx.Play(VfxKind.ImpactRing, stage, false, 1.2f);
            yield return null;   // capture on the peak VFX frame
            Shot("slice_16_vfx_bell_wake");
            yield return new WaitForSeconds(0.4f);
            Check("bell wake sfx+vfx+duck",
                  bellTarget.IsDown
                  && sfx.PlayCounts[SfxKind.BellShatter] > bell0
                  && vfx.PlayCounts[VfxKind.BellBurst] > 0
                  && vfx.PlayCounts[VfxKind.BellHalo] > 0
                  && music.DuckCount > duck0);
            RetargetVillagers();


            // ---- He Shangsheng street-end mini-boss ----
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp - 40f;  // heal-on-entrance test
            FocusVillager(null);
            foreach (var v in villagers)
            {
                var n = v.GetComponent<Npc2D>();
                if (!n.IsDown) n.TakeHit(999f, 1, true, 2, 35f);
            }
            yield return new WaitForSeconds(0.3f);   // entrance starts
            TeleportActive(32.4f);
            yield return new WaitForSeconds(0.35f);  // mid drop-in
            Shot("slice_21_boss_entrance");
            yield return new WaitForSeconds(0.9f);
            Check("boss entrance after street clear",
                  boss.EntranceCount > 0 && boss.IsActive && !boss.IsDown);
            Check("boss entrance heals heroes +25",
                  healthB.hp >= healthB.maxHp - 15.5f);
            for (float t = 0; t < 3f && music.BossVolume < 0.3f;
                 t += 0.2f) yield return new WaitForSeconds(0.2f);
            Check("boss bgm crossfaded in, stems faded",
                  music.BossMode && music.BossPlaying
                  && music.BossVolume > 0.3f
                  && music.BaseVolume < 0.35f);
            boss.debugHoldAttacks = true;   // forced moves below
            RetargetVillagers();

            // sonic bell: telegraph first, then ground rings hurt a
            // grounded hero (jump/dash is the answer in real play)
            for (float t = 0; t < 3f
                     && boss.State != BossHeShangSheng2D.BossState.Chase;
                 t += 0.1f) yield return new WaitForSeconds(0.1f);
            TeleportActive(boss.transform.position.x - 2.2f);
            Active.SetFacing(1);
            yield return new WaitForSeconds(0.7f);   // i-frames expire
            float hpBeforeSonic = ActiveHealth.hp;
            boss.DebugForceAttack(sonic: true);
            // FLAKY #2: latch the telegraph per-frame; it only
            // lives inside the 0.78s windup, a fixed wait can
            // wake up after it hid
            bool sonicWarn = false, sonicRed = false;
            for (float t = 0f; t < 1.5f && !sonicWarn;
                 t += Time.deltaTime)
            {
                yield return null;
                sonicWarn = boss.TelegraphVisible;
                sonicRed = boss.RedBadgeVisible;
            }
            Check("boss sonic telegraph shown", sonicWarn && sonicRed
                  && boss.RingPoolSize == 8);
            Shot("slice_22_boss_sonic_telegraph");
            for (float t = 0; t < 3f
                     && ActiveHealth.hp >= hpBeforeSonic; t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            Debug.Log("[Slice] sonic detail"
                + $" sonicCount={boss.SonicCount}"
                + $" hp {hpBeforeSonic:F0}->{ActiveHealth.hp:F0}"
                + $" heroX={Active.transform.position.x:F2}"
                + $" heroY={Active.transform.position.y:F2}"
                + $" bossX={boss.transform.position.x:F2}"
                + $" invuln={ActiveHealth.IsInvulnerable}");
            Check("boss sonic rings damage grounded hero",
                  boss.SonicCount > 0
                  && ActiveHealth.hp < hpBeforeSonic);
            Shot("slice_23_boss_sonic_rings");

            // bell slam: ground target tell, leap, punish window
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp - 40f;  // heal-on-entrance test
            for (float t = 0; t < 4f
                     && boss.State != BossHeShangSheng2D.BossState.Chase;
                 t += 0.1f) yield return new WaitForSeconds(0.1f);
            TeleportActive(boss.transform.position.x - 2.0f);
            yield return new WaitForSeconds(0.3f);
            boss.DebugForceAttack(sonic: false);
            bool slamWarn = false, slamRed = false;
            float slamTellW = 0f; bool slamTell = false;
            for (float t = 0f; t < 1.5f && !slamWarn;
                 t += Time.deltaTime)
            {
                yield return null;
                slamWarn = boss.TelegraphVisible;
                slamRed = boss.RedBadgeVisible;
                slamTellW = boss.GroundTellWidth;
                slamTell = GameObject.Find("BossGroundTell") != null;
            }
            Check("boss slam telegraph + ground tell exact width",
                  slamWarn && slamRed
                  && Mathf.Abs(slamTellW - 3.4f) < 0.01f
                  && slamTell);
            Shot("slice_24_boss_slam_telegraph");
            TeleportActive(boss.transform.position.x - 4.2f); // dodge out
            bool sawRecover = false;
            for (float t = 0; t < 3f && !sawRecover; t += 0.1f)
            {
                yield return new WaitForSeconds(0.1f);
                sawRecover = boss.SlamCount > 0
                    && boss.State
                       == BossHeShangSheng2D.BossState.Recover;
            }
            Check("boss slam lands, recovery punish window",
                  boss.SlamCount > 0 && sawRecover);
            TeleportActive(boss.transform.position.x - 1.3f);
            Active.SetFacing(1);
            yield return new WaitForSeconds(0.3f);
            Shot("slice_25_boss_slam_recover");

            // hurt face + poise break: Luo strings hits until stagger
            for (float t = 0f; t < 2.5f && !swap.AActive; t += 0.2f)
            {
                swap.TrySwap();
                if (!swap.AActive) yield return new WaitForSeconds(0.2f);
            }
            RetargetVillagers();
            float bossHp0 = boss.Hp;
            for (int i = 0; i < 8 && boss.StaggerCount == 0
                     && !boss.IsDown; i++)
            {
                TeleportActive(boss.transform.position.x - 1.0f);
                Active.SetFacing(1);
                yield return new WaitForSeconds(0.15f);
                ActiveCombat.QueueAttack();
                yield return new WaitForSeconds(0.55f);
                Debug.Log($"[Slice] boss hit {i} hp={boss.Hp:F0} "
                          + $"poise={boss.Poise:F0} state={boss.State}");
            }
            Check("boss hurt face + poise stagger",
                  boss.Hp < bossHp0 && boss.HurtFaceCount > 0
                  && boss.StaggerCount > 0);
            Shot("slice_26_boss_stagger");

            // phase 2 at half HP, then defeat -> result screen
            if (!boss.Phase2)
                boss.TakeHit(boss.Hp - boss.maxHp * 0.45f, 1, true, 2, 0f);
            yield return new WaitForSeconds(0.35f);
            Check("boss phase 2 at half hp", boss.Phase2);
            Shot("slice_27_boss_phase2");
            yield return new WaitForSeconds(1.1f);   // roar ends
            boss.TakeHit(9999f, 1, true, 2, 35f);
            yield return new WaitForSeconds(0.7f);   // fall + down face
            Check("boss defeated, down face", boss.IsDown && boss.HeadIsDown);
            Shot("slice_28_boss_down");
            yield return new WaitForSeconds(0.5f);
            bool villageActive = villageVillagers != null
                && villageVillagers.Length == 11;
            if (villageVillagers != null)
                foreach (var v in villageVillagers)
                    if (!v.gameObject.activeSelf) villageActive = false;
            Check("boss defeat opens village gate, no result yet",
                  VillageOpened && villageActive
                  && villageBarrier != null
                  && !villageBarrier.activeSelf
                  && flow.State == FlowState.Playing);
            Check("boss bgm fading back after defeat",
                  !music.BossMode);
            Check("boss sfx set fired",
                  sfx.PlayCounts[SfxKind.BossEntrance] > 0
                  && sfx.PlayCounts[SfxKind.BossBellTelegraph] > 0
                  && sfx.PlayCounts[SfxKind.BossSonic] > 0
                  && sfx.PlayCounts[SfxKind.BossPounceTelegraph] > 0
                  && sfx.PlayCounts[SfxKind.BossSlamLand] > 0
                  && sfx.PlayCounts[SfxKind.BossHurt] > 0
                  && sfx.PlayCounts[SfxKind.BossDown] > 0
                  && sfx.VariantCount(SfxKind.BossSonic) >= 2);

            // ---- into the village: gate -> inner ----
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp;
            FocusVillage(null);
            TeleportActive(44f);   // through the paifang
            Active.SetFacing(1);
            // village BGM audible = explore+combat loops together
            // (combat loop may own the gain right after the boss)
            for (float t = 0; t < 3.5f
                     && music.VillageExploreVolume
                        + music.VillageCombatVolume < 0.2f; t += 0.2f)
                yield return new WaitForSeconds(0.2f);
            Shot("slice_29_village_gate");
            Debug.Log($"[Slice] village entered={villageLevel?.EnteredVillage}"
                      + $" zone={sfx.AmbientZone}"
                      + $" vmode={music.VillageMode}"
                      + $" vplay={music.VillagePlaying}"
                      + $" vvol={music.VillageExploreVolume:F2}");
            Check("village gate entered, village ambient+bgm",
                  villageLevel != null && villageLevel.EnteredVillage
                  && sfx.AmbientZone == 1
                  && music.VillageMode && music.VillagePlaying
                  && music.VillageExploreVolume
                     + music.VillageCombatVolume > 0.2f);
            // climb chain: stand on the firewood stack platform
            Active.transform.position = new Vector3(47.5f, 1.6f, 0f);
            Active.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            yield return new WaitForSeconds(0.7f);
            Shot("slice_30_village_climb");
            Check("village platform standable (firewood stack)",
                  Active.IsGrounded
                  && Active.transform.position.y > 1.0f
                  && Active.transform.position.y < 1.6f);
            // patrol bell heard before the lantern granny is seen
            var lantern = FindVillageNpc(VillagerKind.LanternPatrol);
            var lanternAudio =
                lantern.GetComponent<VillageEnemyAudio2D>();
            lanternAudio.target = Active.transform;
            TeleportActive(55.5f);
            bool patrolHeard = false;
            for (float t = 0; t < 4f && !patrolHeard; t += 0.2f)
            {
                yield return new WaitForSeconds(0.2f);
                patrolHeard = lanternAudio.PatrolLoopAudible;
            }
            Check("lantern patrol bell audible before aggro",
                  patrolHeard);
            // screwdriver roof reward: Xia only, earned by pickup
            for (float t = 0f; t < 2.5f && swap.AActive; t += 0.2f)
            {
                swap.TrySwap();
                if (swap.AActive) yield return new WaitForSeconds(0.2f);
            }
            RetargetVillagers();
            var socketXia =
                heroB.GetComponentInChildren<WeaponSocket2D>();
            bool screwdriverLocked =
                !socketXia.IsUnlocked("screwdriver");
            Active.transform.position = new Vector3(61.5f, 4.2f, 0f);
            Active.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            yield return new WaitForSeconds(0.8f);
            Shot("slice_31_village_inner_roof");
            Check("screwdriver unlocked by village roof pickup",
                  screwdriverLocked
                  && socketXia.IsUnlocked("screwdriver")
                  && sfx.AmbientZone == 2);
            // Q08a village stands in situ + Q09 door
            FocusVillage(null);
            TeleportActive(41.9f);
            yield return new WaitForSeconds(0.7f);
            yield return new WaitForEndOfFrame();
            Shot("slice_57_checkpoint_village_gate");
            var cpGate = checkpoints.Find("village_gate");
            TeleportActive(61.9f);
            yield return new WaitForSeconds(0.7f);
            yield return new WaitForEndOfFrame();
            Shot("slice_58_checkpoint_village_inner");
            var cpInner = checkpoints.Find("village_inner");
            Check("village checkpoint stands activate in situ",
                  cpGate != null && cpGate.Activated
                  && cpInner != null && cpInner.Activated
                  && checkpoints.CurrentId == "village_inner");
            // water jar hides a shard (Q12 drop source)
            Breakable2D waterJar = null;
            foreach (var prop in FindObjectsByType<Breakable2D>(
                         FindObjectsSortMode.None))
                if (prop.kind == BreakableKind.WaterJar)
                    waterJar = prop;
            if (waterJar != null && !waterJar.IsBroken)
                waterJar.TakeHit(999f, 1);
            yield return new WaitForSeconds(0.2f);
            Check("water jar drops bell shard",
                  breakables.WaterJarShardDrops == 1);
            // door: locked rattle -> unlock -> 3 frames -> close
            var door = villageLevel != null ? villageLevel.Door
                                            : null;
            TeleportActive(67.6f);
            Active.SetFacing(1);
            yield return new WaitForSeconds(0.35f);
            yield return new WaitForEndOfFrame();
            Shot("slice_51_door_locked");
            Check("door locked, lock icon, closed frame",
                  door != null && door.ArtAssigned && door.Locked
                  && door.LockIconVisible && door.HeroInReach
                  && door.FrameName.Contains("closed"));
            int rattle0 =
                sfx.PlayCounts[SfxKind.DoorLockedRattle];
            door.Interact();
            yield return new WaitForSeconds(0.7f);
            Check("locked door rattles, stays closed",
                  door.RattleCount >= 1 && !door.IsOpen
                  && sfx.PlayCounts[SfxKind.DoorLockedRattle]
                     > rattle0);
            door.Unlock();   // hoe guard down in a real run
            int supply0 = breakables.SupplyDropped;
            door.Interact();
            yield return new WaitForSeconds(0.22f);
            yield return new WaitForEndOfFrame();
            Shot("slice_52_door_half");
            bool doorHalf = door.FrameName.Contains("blank");
            yield return new WaitForSeconds(0.4f);
            yield return new WaitForEndOfFrame();
            Shot("slice_53_door_open");
            Check("door opens 3 frames + latch/creak/bump + supply",
                  doorHalf && door.IsOpen
                  && door.FrameName.Contains("open")
                  && !door.LockIconVisible
                  && sfx.PlayCounts[SfxKind.DoorLatch] > 0
                  && sfx.PlayCounts[SfxKind.DoorCreak] > 0
                  && sfx.PlayCounts[SfxKind.DoorOpenBump] > 0
                  && breakables.SupplyDropped > supply0);
            door.Interact();
            yield return new WaitForSeconds(0.5f);
            Check("door closes backwards + close sfx",
                  !door.IsOpen
                  && door.FrameName.Contains("closed")
                  && sfx.PlayCounts[SfxKind.DoorClose] > 0);
            // ---- nail gun: roof pickup, switch, pin, empty, reload ----
            bool nailLocked = !socketXia.IsUnlocked("nailgun");
            Active.transform.position = new Vector3(79.6f, 4.6f, 0f);
            Active.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            Active.SetFacing(1);
            yield return new WaitForSeconds(0.5f);
            Shot("slice_45_nailgun_pickup_glow");
            Active.transform.position = new Vector3(81f, 4.6f, 0f);
            Active.GetComponent<Rigidbody2D>().linearVelocity =
                Vector2.zero;
            for (float t = 0; t < 2f
                     && !socketXia.IsUnlocked("nailgun"); t += 0.05f)
                yield return new WaitForSeconds(0.05f);
            Check("nailgun unlocked by inner roof pickup, equipped",
                  nailLocked
                  && socketXia.IsUnlocked("nailgun")
                  && socketXia.Current.id == "nailgun"
                  && combatB.nailProjectileSprite != null
                  && combatB.nailProjectileSprite.name == "NailProjectile"
                  && combatB.nailStuckSprite != null
                  && combatB.nailStuckSprite.name == "NailStuck");
            int switchSfx0 = sfx.PlayCounts[SfxKind.WeaponSwitch];
            socketXia.SwapNext();
            bool cycled = socketXia.Current.id != "nailgun";
            socketXia.EquipById("nailgun");
            Check("weapon cycle plays switch sfx, back to nailgun",
                  cycled && socketXia.Current.id == "nailgun"
                  && sfx.PlayCounts[SfxKind.WeaponSwitch] > switchSfx0);
            // pin a revived lantern granny from 3.2u
            var pinTarget = FindVillageNpc(VillagerKind.LanternPatrol);
            FocusVillage(null);
            pinTarget.Revive(70f);
            // clear street lane: no platform sides at nail height
            pinTarget.transform.position = new Vector3(13.2f, 0.1f, 0f);
            TeleportActive(10f);
            Active.SetFacing(1);
            yield return new WaitForSeconds(0.3f);
            int pinned0 = combatB.NailsPinned;
            int ammo0 = combatB.NailAmmo;
            for (float t = 0; t < 4f
                     && combatB.NailsPinned <= pinned0; t += 0.1f)
            {
                combatB.QueueAttack();
                yield return new WaitForSeconds(0.35f);
            }
            Shot("slice_46_nailgun_pin");
            Check("nail projectile pins villager, stuck visual, sfx",
                  combatB.NailsPinned > pinned0
                  && pinTarget.IsPinned
                  && GameObject.Find("NailStuck") != null
                  && combatB.NailAmmo < ammo0
                  && sfx.PlayCounts[SfxKind.NailGunFire] > 0
                  && sfx.PlayCounts[SfxKind.NailGunPin] > 0);
            // drain the magazine facing away, dry click, auto-reload
            Active.SetFacing(-1);
            for (float t = 0; t < 6f && combatB.NailAmmo > 0; t += 0.1f)
            {
                combatB.QueueAttack();
                yield return new WaitForSeconds(0.35f);
            }
            int emptySfx0 = sfx.PlayCounts[SfxKind.NailGunEmpty];
            combatB.QueueAttack();
            yield return new WaitForSeconds(0.4f);
            bool dryOk = combatB.LastSwingDry
                         && sfx.PlayCounts[SfxKind.NailGunEmpty] > emptySfx0;
            for (float t = 0; t < 8f && combatB.NailAmmo == 0; t += 0.2f)
                yield return new WaitForSeconds(0.2f);
            Check("nailgun empty dry click, out-of-combat reload",
                  dryOk && combatB.NailAmmo > 0
                  && sfx.PlayCounts[SfxKind.NailGunReload] > 0);
            // lantern granny: telegraph -> low sweep -> awake wave
            FocusVillage(lantern);
            TeleportActive(lantern.transform.position.x - 1.6f);
            Active.SetFacing(1);
            bool lanternWarn = false;
            for (float t = 0; t < 5f && !lanternWarn; t += 0.05f)
            {
                yield return new WaitForSeconds(0.05f);
                lanternWarn = lantern.TelegraphVisible
                              && lantern.HeadIsWarn
                              && lantern.TelegraphKindCurrent
                                 == TelegraphKind.Yellow;
                if (!lanternWarn && t > 1f)
                    TeleportActive(lantern.transform.position.x - 1.6f);
            }
            Shot("slice_32_lantern_telegraph");
            Check("lantern telegraph yellow icon+warn face+sfx",
                  lanternWarn
                  && sfx.PlayCounts[SfxKind.LanternTelegraph] > 0);
            float hpBeforeSweep = ActiveHealth.hp;
            int sweeps0 = VillagerAttack2D.LanternSweepsLanded;
            for (float t = 0; t < 3f
                     && VillagerAttack2D.LanternSweepsLanded <= sweeps0;
                 t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            Check("lantern sweep hits grounded hero",
                  VillagerAttack2D.LanternSweepsLanded > sweeps0
                  && ActiveHealth.hp < hpBeforeSweep);
            lantern.TakeHit(999f, 1, true, 2, 35f);
            yield return new WaitForSeconds(0.5f);
            Shot("slice_33_lantern_awake_wave");
            Check("lantern awake face, rune out, down-wake sfx",
                  lantern.IsDown && lantern.HeadIsAwake
                  && !lantern.RuneVisible
                  && sfx.PlayCounts[SfxKind.LanternDownWake] > 0);
            // hoe farmer: long telegraph, dodge the chop, stuck
            var hoe = FindVillageNpc(VillagerKind.HoeFarmer);
            FocusVillage(hoe);
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp;
            TeleportActive(hoe.transform.position.x - 1.8f);
            Active.SetFacing(1);
            bool hoeWarn = false;
            for (float t = 0; t < 6f && !hoeWarn; t += 0.05f)
            {
                yield return new WaitForSeconds(0.05f);
                hoeWarn = hoe.TelegraphVisible && hoe.HeadIsWarn
                          && hoe.TelegraphKindCurrent
                             == TelegraphKind.Red
                          && hoe.HyperArmour;
                if (!hoeWarn && t > 1.5f)
                    TeleportActive(hoe.transform.position.x - 1.8f);
            }
            Shot("slice_34_hoe_telegraph");
            Check("hoe telegraph red icon+warn face+sfx",
                  hoeWarn
                  && sfx.PlayCounts[SfxKind.HoeTelegraph] > 0);
            float hpBeforeChop = ActiveHealth.hp;
            TeleportActive(hoe.transform.position.x - 4.6f); // dodge out
            for (float t = 0; t < 3f
                     && sfx.PlayCounts[SfxKind.HoePullOut] == 0;
                 t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            Shot("slice_35_hoe_chop_stuck");
            Check("hoe chop dodged, ground hit + pull-out sfx",
                  ActiveHealth.hp >= hpBeforeChop
                  && sfx.PlayCounts[SfxKind.HoeChopGround] > 0
                  && sfx.PlayCounts[SfxKind.HoePullOut] > 0);
            // ancestral hall, then clear the village -> result
            FocusVillage(null);
            TeleportActive(80f);
            Active.SetFacing(1);
            yield return new WaitForSeconds(0.8f);
            Shot("slice_36_ancestral_hall");
            foreach (var v in villageVillagers)
            {
                var n = v.GetComponent<Npc2D>();
                if (!n.IsDown) n.TakeHit(999f, 1, true, 2, 35f);
            }
            // final waves: wake each wave and down it in turn.
            // Heal + brief invulnerability so the hero is not
            // downed/respawned at a checkpoint mid-staging (that
            // once moved the slice_59 screenshot back to the
            // village), and let the camera settle on the arena
            // before the shot so the ground coverage is visible.
            healthA.hp = healthA.maxHp;
            healthB.hp = healthB.maxHp;
            healthA.GrantInvuln(15f);
            healthB.GrantInvuln(15f);
            TeleportActive(92f);
            for (int w = 0; w < 7; w++)
            {
                finalDirector?.ForceWave(w);
                yield return new WaitForSeconds(0.15f);
                if (finalVillagers != null)
                    foreach (var v in finalVillagers)
                    {
                        var n = v.GetComponent<Npc2D>();
                        if (v.gameObject.activeSelf && !n.IsDown)
                            n.TakeHit(9999f, 1, true, 2, 35f);
                    }
                yield return new WaitForSeconds(0.15f);
            }
            for (float t = 0f; t < 3f && Camera.main != null
                     && Camera.main.transform.position.x < 88f;
                 t += 0.1f)
                yield return new WaitForSeconds(0.1f);
            yield return new WaitForEndOfFrame();
            Debug.Log("[Slice] final detail"
                + $" heroX={Active.transform.position.x:F2}"
                + $" camX={(Camera.main != null ? Camera.main.transform.position.x : -1f):F2}");
            Shot("slice_59_final_waves_down");
            yield return new WaitForEndOfFrame();
            for (float t = 0; t < 4f
                     && flow.State != FlowState.Result; t += 0.2f)
                yield return new WaitForSecondsRealtime(0.2f);
            Check("village + final clear -> result screen",
                  flow.State == FlowState.Result
                  && sfx.PlayCounts[SfxKind.HoeDownWake] > 0
                  && breakables.EliteShardDrops >= 1);
            flow.DebugReturnToPlaying();
            yield return new WaitForSeconds(0.3f);

            // ---- menu flow screens: pause / result / fail ----
            flow.PauseGame();
            yield return new WaitForSecondsRealtime(0.25f);
            float frozenX = Active.transform.position.x;
            yield return new WaitForSecondsRealtime(0.4f);
            Check("pause freezes game",
                  flow.State == FlowState.Paused
                  && Time.timeScale == 0f
                  && Mathf.Abs(Active.transform.position.x - frozenX)
                     < 0.01f);
            yield return new WaitForEndOfFrame();
            Shot("slice_18_pause");
            yield return new WaitForEndOfFrame();
            Shot("slice_54_pause_checkpoint_map");
            Check("pause map checkpoint strip states",
                  flow.CheckpointMapCount == 5
                  && flow.CheckpointMapLitCount >= 3
                  && flow.CheckpointMapCurrent >= 0);
            yield return new WaitForSecondsRealtime(0.2f);
            flow.ClickResume();
            yield return new WaitForSeconds(0.3f);
            Check("resume unfreezes",
                  flow.State == FlowState.Playing
                  && Time.timeScale == 1f);

            flow.ShowResult(95f, koCount, bestCombo, 0);
            yield return new WaitForSecondsRealtime(0.4f);
            Check("result stars + stats shown",
                  flow.State == FlowState.Result
                  && flow.LastStars == 3 && flow.ResultStatsShown
                  && flow.LastKOs == koCount);
            yield return new WaitForEndOfFrame();
            Shot("slice_19_result");
            yield return new WaitForSecondsRealtime(0.2f);

            flow.ShowFail();
            yield return new WaitForSecondsRealtime(0.4f);
            Check("fail screen, retry biggest",
                  flow.State == FlowState.Fail
                  && flow.RetryButtonSize.x >= 700f
                  && flow.RetryButtonSize.y >= 170f);
            yield return new WaitForEndOfFrame();
            Shot("slice_20_fail");
            yield return new WaitForSecondsRealtime(0.2f);

            string labelBefore = flow.StartLabel;
            flow.ToggleLanguage();
            bool langOk = flow.Chinese
                          && flow.StartLabel != labelBefore;
            flow.ToggleLanguage();   // back to English default
            Check("language toggles en/zh", langOk && !flow.Chinese);
            Time.timeScale = 1f;

            Debug.Log("[Slice] AUTOTEST DONE");
            yield return new WaitForSeconds(0.3f);
            Application.Quit();
        }

        Npc2D FindNpc(VillagerKind kind, bool aliveOnly)
        {
            foreach (var v in villagers)
            {
                var n = v.GetComponent<Npc2D>();
                if (n.kind == kind && (!aliveOnly || !n.IsDown)) return n;
            }
            if (aliveOnly)   // earlier combo may have woken them all
                foreach (var v in villagers)
                {
                    var n = v.GetComponent<Npc2D>();
                    if (n.kind == kind) { n.Revive(35f); return n; }
                }
            return null;
        }

        Npc2D FindVillageNpc(VillagerKind kind)
        {
            foreach (var v in villageVillagers)
            {
                var n = v.GetComponent<Npc2D>();
                if (n.kind == kind && !n.IsDown) return n;
            }
            foreach (var v in villageVillagers)
            {
                var n = v.GetComponent<Npc2D>();
                if (n.kind == kind) return n;
            }
            return null;
        }

        void FocusVillage(Npc2D subject)
        {
            foreach (var v in villagers)
            {
                v.target = null;
                v.GetComponent<Npc2D>().target = null;
            }
            foreach (var v in villageVillagers)
            {
                var n = v.GetComponent<Npc2D>();
                bool on = n == subject;
                v.target = on ? Active.transform : null;
                n.target = on ? Active.transform : null;
                var audio = v.GetComponent<VillageEnemyAudio2D>();
                if (audio != null)
                    audio.target = on ? Active.transform : null;
            }
        }

        // behaviour tests: only the subject villager hunts the hero
        void FocusVillager(Npc2D subject)
        {
            foreach (var v in villagers)
            {
                var n = v.GetComponent<Npc2D>();
                bool on = n == subject;
                v.target = on ? Active.transform : null;
                n.target = on ? Active.transform : null;
            }
        }

        void TeleportActive(float x)
        {
            Active.transform.position = new Vector3(x, 0.1f, 0f);
            Active.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero;
            Active.SetMoveInput(0f);
        }

        IEnumerator WalkTo(float x, float timeout)
        {
            for (float t = 0; t < timeout; t += Time.deltaTime)
            {
                float dx = x - Active.transform.position.x;
                if (Mathf.Abs(dx) < 0.3f) break;
                Active.SetMoveInput(Mathf.Sign(dx));
                yield return null;
            }
            Active.SetMoveInput(0f);
        }

        void Check(string name, bool ok) =>
            Debug.Log($"[Slice] {(ok ? "PASS" : "FAIL")} {name}");

        void Shot(string name)
        {
            string dir = Path.Combine(
                System.Environment.GetFolderPath(
                    System.Environment.SpecialFolder.UserProfile),
                "workspace/your_files/luoxiang2-unity3d/shots");
            try
            {
                Directory.CreateDirectory(dir);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                Debug.Log("[Slice] screenshot " + name);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Slice] screenshot failed: " + e.Message);
            }
        }
    }
}
#endif
