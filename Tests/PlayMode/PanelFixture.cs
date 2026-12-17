#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace DialogueSystem.Tests
{
    // Use the shipped prefab in a fresh test scene. No dependency on the Sandbox demo.
    public abstract class PanelFixture
    {
        protected GameObject Host;
        protected PanelRenderer Panel;
        protected VisualElement Root;
        protected DialogueView View;

        protected static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>("Packages/com.ra1ngo.dialogue-system/Runtime/" + path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        protected static IEnumerator Until(Func<bool> ready, string description)
        {
            float deadline = Time.realtimeSinceStartup + 8f;
            while (!ready())
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("Timeout: " + description);
                yield return null;
            }
        }

        private void OnPanel(PanelRenderer renderer, VisualElement root) => Root = root;

        [UnitySetUp]
        public IEnumerator CreatePanel()
        {
            Host = Object.Instantiate(Load<GameObject>("Dialogue/UI/DialogueUI.prefab"));
            Panel = Host.GetComponent<PanelRenderer>();
            View = Host.GetComponent<DialogueView>();
            Panel.RegisterUIReloadCallback(OnPanel);
            yield return Until(() => Root?.panel != null && View.IsBootstrapped, "UI Toolkit layout");
            Prepare();
        }

        protected abstract void Prepare();
        protected virtual void Release() { }

        [UnityTearDown]
        public IEnumerator DestroyPanel()
        {
            try { Release(); }
            finally
            {
                if (Panel) Panel.UnregisterUIReloadCallback(OnPanel);
                if (Host) Object.Destroy(Host);
                Root = null;
            }
            yield return null;
        }
    }
}
#endif
