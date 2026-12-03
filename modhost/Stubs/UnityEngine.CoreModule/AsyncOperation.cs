// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace UnityEngine
{
    /// <summary>
    /// Plan 1641: an asynchronous load (the body-config and texture-loader mods load bundles this way). Every load here finishes before it is handed back
    /// (<see cref="isDone"/> true, progress 1), so a coroutine that yields one resumes on the next tick, and a handler added to <see cref="completed"/> runs at
    /// once [H: the engine runs it on a later frame].
    /// </summary>
    public class AsyncOperation : YieldInstruction
    {
        private Action<AsyncOperation> _completed;

        public bool isDone => true;

        public float progress => 1f;

        public int priority { get; set; }

        public bool allowSceneActivation { get; set; } = true;

        public event Action<AsyncOperation> completed
        {
            add
            {
                _completed += value;
                value?.Invoke(this);
            }
            remove => _completed -= value;
        }
    }
}
