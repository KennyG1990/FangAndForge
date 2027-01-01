using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace FangAndForge
{
    /// <summary>
    /// P06 Art &amp; UX (Issue #25) — Minimal, zero-clutter diegetic client HUD element:
    ///   - Crisp directional swing reticle tick (`Overhead / Left / Right / Thrust`) anchored to CenterMiddle
    ///     (resolution-independent) only while wielding a melee weapon.
    ///   - Compact stamina / guard / spear-brace / counterstrike line anchored above the hotbar that hides
    ///     automatically at full stamina outside combat.
    ///   - Subtle 4-state trauma condition readout (`Bleed / Fracture / Concussion / Sepsis`) that never obscures center view.
    /// Zero Harmony; strictly click-through (`ShouldReceiveMouseEvents() => false`) so hotbar/inventory clicks are never swallowed,
    /// allocates only when displayed text changes, and unregisters its tick listener on both close and dispose.
    /// </summary>
    public sealed class HudElementFangForgeCombat : HudElement
    {
        long tickListenerId;
        string lastReticle = "";
        string lastStatus = "";
        string lastTrauma = "";
        long lastBleedAudioMs;
        bool wasExhausted;

        public override bool Focusable => false;
        public override bool UnregisterOnClose => true;
        public override bool ShouldReceiveMouseEvents() => false;
        public override bool ShouldReceiveKeyboardEvents() => false;

        public HudElementFangForgeCombat(ICoreClientAPI capi) : base(capi)
        {
            if (capi?.Gui != null)
            {
                ComposeHud();
            }
            if (capi?.Event != null)
            {
                tickListenerId = capi.Event.RegisterGameTickListener(OnHudTick, 100);
            }
        }

        void ComposeHud()
        {
            CairoFont MakeFont(double size, double[] color) =>
                CairoFont.WhiteSmallText()
                    .WithFontSize((float)size)
                    .WithColor(color)
                    .WithStroke(new double[] { 0, 0, 0, 0.9 }, 2)
                    .WithOrientation(EnumTextOrientation.Center);

            var root = ElementBounds.Fill;
            var reticleBounds = ElementBounds.Fixed(EnumDialogArea.CenterMiddle, 0, 34, 320, 26);
            var statusBounds = ElementBounds.Fixed(EnumDialogArea.CenterBottom, 0, -138, 560, 24);
            var traumaBounds = ElementBounds.Fixed(EnumDialogArea.CenterBottom, 0, -114, 560, 24);

            SingleComposer = capi.Gui.CreateCompo("fangforge:combathud", root)
                .AddDynamicText("", MakeFont(14, new double[] { 0.88, 0.86, 0.80, 0.85 }), reticleBounds, "reticle")
                .AddDynamicText("", MakeFont(13, new double[] { 0.96, 0.85, 0.56, 0.92 }), statusBounds, "status")
                .AddDynamicText("", MakeFont(13, new double[] { 0.96, 0.36, 0.32, 0.95 }), traumaBounds, "trauma")
                .Compose();
        }

        void OnHudTick(float dt)
        {
            var pe = capi?.World?.Player?.Entity;
            if (pe == null || SingleComposer == null) return;
            if (!pe.Alive)
            {
                if (lastReticle != "") { lastReticle = ""; SingleComposer.GetDynamicText("reticle")?.SetNewText(""); }
                if (lastStatus != "") { lastStatus = ""; SingleComposer.GetDynamicText("status")?.SetNewText(""); }
                if (lastTrauma != "") { lastTrauma = ""; SingleComposer.GetDynamicText("trauma")?.SetNewText(""); }
                wasExhausted = false;
                return;
            }

            var mainStack = pe.RightHandItemSlot?.Itemstack;
            var profile = FangForgeWeaponHeuristics.Classify(mainStack, capi);
            bool combatReady = profile.IsCombatWeapon
                && profile.Archetype is not (WeaponArchetype.BowRanged or WeaponArchetype.Harpoon)
                && !FangForgeWeaponHeuristics.IsNonCombatUtilityTool(mainStack);

            float stamina = pe.WatchedAttributes.GetFloat(EntityBehaviorCombatState.AttrStamina, 100f);
            float maxStamina = Math.Max(1f, pe.WatchedAttributes.GetFloat(EntityBehaviorCombatState.AttrMaxStamina, 100f));
            bool guarding = pe.WatchedAttributes.GetBool(EntityBehaviorCombatState.AttrGuarding, false);
            bool bracing = pe.WatchedAttributes.GetBool(EntityBehaviorCombatState.AttrBracing, false);
            bool counterReady = pe.WatchedAttributes.GetBool(EntityBehaviorCombatState.AttrCounterReady, false);
            bool exhausted = pe.WatchedAttributes.GetBool(EntityBehaviorCombatState.AttrExhausted, false);

            long nowMs = capi.World.ElapsedMilliseconds;
            var lastFb = FangForgeCombatManager.LastClientFeedback;
            long fbAgeMs = nowMs - FangForgeCombatManager.LastClientFeedbackAtMs;
            int pulseWindowMs = lastFb != null ? Math.Max(260, lastFb.HitStopMs * 5) : 0;
            bool showHitStopPulse = lastFb != null && fbAgeMs >= 0 && fbAgeMs <= pulseWindowMs;

            // 1. Directional Reticle Tick + Local Visual Hit-Stop Pulse (never freezes server or input!)
            string reticleText = "";
            if (showHitStopPulse && lastFb.EventKind is "parry" or "guard_break" or "wall_clank" or "evade" or "armor_deflect")
            {
                reticleText = lastFb.EventKind switch
                {
                    "parry" => "[ * PARRY * ]",
                    "guard_break" => "[ * GUARD BREAK * ]",
                    "wall_clank" => "[ ! CLANK ! ]",
                    "evade" => "[ ~ EVADE ~ ]",
                    _ => "[ ! DEFLECT ! ]"
                };
            }
            else if (counterReady)
            {
                reticleText = "[ * COUNTER * ]";
            }
            else if (bracing)
            {
                reticleText = "[ ^ BRACE ^ ]";
            }
            else if (guarding)
            {
                reticleText = "[ = GUARD = ]";
            }
            else if (combatReady)
            {
                reticleText = FangForgeCombatManager.CurrentPreviewDirection switch
                {
                    SwingDirection.Overhead => "[ v ]",
                    SwingDirection.Left => "[ < ]",
                    SwingDirection.Right => "[ > ]",
                    _ => "[ ^ ]"
                };
            }

            // 2. Compact Combat Stamina / Guard Line (auto-hides outside combat when stamina is full)
            string statusText = "";
            if (guarding || bracing || counterReady || exhausted || stamina < maxStamina - 0.5f)
            {
                string tag = counterReady ? " · COUNTERSTRIKE READY"
                    : bracing ? " · SPEAR BRACE"
                    : guarding ? " · GUARD"
                    : exhausted ? " · WINDED"
                    : "";
                statusText = $"Stamina {(int)Math.Round(stamina)}/{(int)Math.Round(maxStamina)}{tag}";
            }

            // 3. Subtle 4-State Physical Trauma Readout (hidden when uninjured) + throttled local cues
            string traumaText = BuildTraumaReadout(pe);

            int bleedSev = pe.WatchedAttributes.GetInt(EntityBehaviorTrauma.AttrBleedSeverity, 0);
            if (bleedSev > 0 && nowMs - lastBleedAudioMs >= 4500)
            {
                lastBleedAudioMs = nowMs;
                capi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/squish1"), pe, null, false, 6f, 0.18f);
            }
            if (exhausted && !wasExhausted)
            {
                capi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/bellows"), pe, null, false, 6f, 0.22f);
            }
            wasExhausted = exhausted;

            if (reticleText != lastReticle)
            {
                lastReticle = reticleText;
                SingleComposer.GetDynamicText("reticle")?.SetNewText(reticleText);
            }
            if (statusText != lastStatus)
            {
                lastStatus = statusText;
                SingleComposer.GetDynamicText("status")?.SetNewText(statusText);
            }
            if (traumaText != lastTrauma)
            {
                lastTrauma = traumaText;
                SingleComposer.GetDynamicText("trauma")?.SetNewText(traumaText);
            }
        }

        static string BuildTraumaReadout(EntityAgent pe)
        {
            int bleedSev = pe.WatchedAttributes.GetInt(EntityBehaviorTrauma.AttrBleedSeverity, 0);
            float fracSec = pe.WatchedAttributes.GetFloat(EntityBehaviorTrauma.AttrFractureSec, 0f);
            bool splinted = pe.WatchedAttributes.GetBool(EntityBehaviorTrauma.AttrFractureSplinted, false);
            float concSec = pe.WatchedAttributes.GetFloat(EntityBehaviorTrauma.AttrConcussionSec, 0f);
            float sepSec = pe.WatchedAttributes.GetFloat(EntityBehaviorTrauma.AttrSepsisSec, 0f);

            if (bleedSev <= 0 && fracSec <= 0f && concSec <= 0f && sepSec <= 0f) return "";

            var parts = new List<string>(4);
            if (bleedSev > 0) parts.Add($"BLEED Lv{bleedSev}");
            if (fracSec > 0f) parts.Add(splinted ? "FRACTURE (Splinted)" : "FRACTURE (Limp)");
            if (concSec > 0f) parts.Add("CONCUSSION");
            if (sepSec > 0f) parts.Add("SEPSIS");
            return string.Join(" · ", parts);
        }

        void UnregisterTickListener()
        {
            if (tickListenerId != 0 && capi?.Event != null)
            {
                capi.Event.UnregisterGameTickListener(tickListenerId);
                tickListenerId = 0;
            }
        }

        public override void OnGuiClosed()
        {
            UnregisterTickListener();
            base.OnGuiClosed();
        }

        public override void Dispose()
        {
            UnregisterTickListener();
            base.Dispose();
        }
    }
}
