// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// A centred, spring-loaded rate control (plan 077 follow-up). It rests in the middle; while it is
    /// held off centre it reports a rate every frame, shaped so small deflections are fine and the ends
    /// are coarse; released, it springs back and reports nothing. Built by <see cref="UiKit.SpringSlider"/>.
    /// </summary>
    public class UiSpringSlider : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>
        /// Rate curve exponent: rate = max × |d|^Exponent × sign(d), with d the deflection in -1..1.
        /// 3 gives 1/1000 of the top rate at a tenth of the travel. [H] our choice.
        /// </summary>
        public static float Exponent = 3f;

        /// <summary>The underlying slider (value -1..1, 0 = centre).</summary>
        public Slider Slider;

        /// <summary>Rate at full deflection, in the caller's units per second.</summary>
        public double MaxRate;

        /// <summary>Called every held frame with (rate, unscaled delta time).</summary>
        public Action<double, float> OnHold;

        private bool _held;
        private float _scriptedDeflection;
        private float _scriptedUntil = -1f;

        /// <summary>The rate for a deflection in -1..1.</summary>
        public double RateFor(float deflection)
        {
            var d = Mathf.Clamp(deflection, -1f, 1f);
            return Math.Sign(d) * MaxRate * Math.Pow(Math.Abs(d), Exponent);
        }

        /// <summary>Harness: hold the slider at <paramref name="deflection"/> for <paramref name="seconds"/> (real time).</summary>
        public void HoldFor(float deflection, float seconds)
        {
            _scriptedDeflection = Mathf.Clamp(deflection, -1f, 1f);
            _scriptedUntil = Time.unscaledTime + seconds;
        }

        public void OnPointerDown(PointerEventData eventData) => _held = true;

        public void OnPointerUp(PointerEventData eventData) => _held = false;

        private void Update()
        {
            if (Slider == null) return;
            var scripted = Time.unscaledTime < _scriptedUntil;
            if (scripted)
                Slider.SetValueWithoutNotify(_scriptedDeflection);
            else if (!_held && Mathf.Abs(Slider.value) > 1e-6f)
                Slider.SetValueWithoutNotify(0f); // spring back

            if ((_held || scripted) && Mathf.Abs(Slider.value) > 1e-4f)
                OnHold?.Invoke(RateFor(Slider.value), Time.unscaledDeltaTime);
        }
    }
}
