using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AlgoVenture.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlgoVenture.Infrastructure.Scenes
{
    public sealed class SceneNavigator : ISceneNavigator
    {
        private readonly IReadOnlyDictionary<AppScene, string> _scenes;
        private readonly Action<AppScene> _showLoading;
        private readonly Action _hideLoading;
        public bool IsLoading { get; private set; }

        public SceneNavigator(IReadOnlyDictionary<AppScene, string> scenes,
            Action<AppScene> showLoading = null, Action hideLoading = null)
        {
            _scenes = scenes;
            _showLoading = showLoading;
            _hideLoading = hideLoading;
        }

        public async Task NavigateAsync(AppScene scene)
        {
            if (IsLoading) return;
            if (!_scenes.TryGetValue(scene, out string path) || string.IsNullOrWhiteSpace(path))
                throw new InvalidOperationException($"No scene registered for {scene}.");
            if (SceneManager.GetActiveScene().path == path) return;
            IsLoading = true;
            try
            {
                if (_showLoading != null)
                {
                    _showLoading(scene);
                    // Give the outgoing scene a frame to draw the overlay before starting the load.
                    await Awaitable.NextFrameAsync();
                }

                var operation = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
                if (operation == null) throw new InvalidOperationException($"Could not load {path}.");
                var completion = new TaskCompletionSource<bool>();
                operation.completed += _ => completion.TrySetResult(true);
                if (operation.isDone) completion.TrySetResult(true);
                await completion.Task;
            }
            finally
            {
                IsLoading = false;
                _hideLoading?.Invoke();
            }
        }
    }
}
