using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public class UnityMainThreadDispatcher : MonoBehaviour
{
    private static UnityMainThreadDispatcher _instance;
    private static readonly Queue<Action> _actions = new Queue<Action>();

    public static UnityMainThreadDispatcher Instance()
    {
        if (_instance == null)
        {
            var go = new GameObject("UnityMainThreadDispatcher");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<UnityMainThreadDispatcher>();
        }
        return _instance;
    }

    public void Enqueue(Action action)
    {
        if (action == null) return;
        lock (_actions) _actions.Enqueue(action);
    }

    public Task EnqueueAsync(Action action)
    {
        if (action == null) return Task.CompletedTask;
        var tcs = new TaskCompletionSource<bool>();
        Enqueue(() =>
        {
            try { action(); tcs.SetResult(true); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        return tcs.Task;
    }

    void Update()
    {
        lock (_actions)
        {
            while (_actions.Count > 0)
            {
                var a = _actions.Dequeue();
                try { a(); } catch (Exception ex) { Debug.LogException(ex); }
            }
        }
    }
}
