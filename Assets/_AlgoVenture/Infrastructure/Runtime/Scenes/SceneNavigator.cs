using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AlgoVenture.Core;
using UnityEngine.SceneManagement;

namespace AlgoVenture.Infrastructure.Scenes
{
    public sealed class SceneNavigator : ISceneNavigator
    {
        private readonly IReadOnlyDictionary<AppScene, string> _scenes;
        public bool IsLoading { get; private set; }

        public SceneNavigator(IReadOnlyDictionary<AppScene, string> scenes) => _scenes = scenes;

        public async Task NavigateAsync(AppScene scene)
        {
            if (IsLoading) return;
            if (!_scenes.TryGetValue(scene, out string path) || string.IsNullOrWhiteSpace(path))
                throw new InvalidOperationException($"No scene registered for {scene}.");
            if (SceneManager.GetActiveScene().path == path) return;
            IsLoading = true;
            try
            {
                var operation = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
                if (operation == null) throw new InvalidOperationException($"Could not load {path}.");
                var completion = new TaskCompletionSource<bool>();
                operation.completed += _ => completion.TrySetResult(true);
                if (operation.isDone) completion.TrySetResult(true);
                await completion.Task;
            }
            finally { IsLoading = false; }
        }
    }
}
