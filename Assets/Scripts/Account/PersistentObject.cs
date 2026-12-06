using System.Collections.Generic;
using UnityEngine;

// Added during the rebuild (not part of the original write-up).
// Keeps the "Main" object (Main, Web and SceneLoader) alive between scenes, so that the
// logged-in user's details held by Web survive a scene change. Every scene contains a copy
// of the Main object, which lets any scene be played directly from the editor; copies in
// later scenes are removed before their own Awake methods run.
[DefaultExecutionOrder(-1000)]
public class PersistentObject : MonoBehaviour
{
    private static readonly Dictionary<string, PersistentObject> instances = new Dictionary<string, PersistentObject>();

    [SerializeField] private string key = "Main";

    private void Awake()
    {
        PersistentObject existing;
        if (instances.TryGetValue(key, out existing) && existing != null && existing != this)
        {
            DestroyImmediate(gameObject);
            return;
        }

        instances[key] = this;
        DontDestroyOnLoad(gameObject);
    }
}
