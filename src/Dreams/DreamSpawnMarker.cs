using System;
using UnityEngine;
using ReddeqsUtilitySorcery.Input;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Dreams
{
    public sealed class DreamSpawnMarker : MonoBehaviour, Hoverable, Interactable
    {
        internal string RoomId { get; private set; }
        internal string MarkerId { get; private set; }
        private DreamMarkerType kind;
        internal string[] Types { get; private set; }
        private string caption = "Loot";
        private Material[] colors;
        private Renderer[] renderers;
        private TextMesh label;
        private readonly AbilityHoldGesture gesture = new AbilityHoldGesture();
        internal const float HoldSeconds = .5f;
        internal void CreateVisual(Material[] palette, Font font, bool interactive)
        {
            colors = palette;
            void Shape(string name, Vector3 position, Vector3 size, Quaternion rotation)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube); part.name = name;
                part.transform.SetParent(transform, false); part.transform.localPosition = position;
                part.transform.localScale = size; part.transform.localRotation = rotation;
                DestroyImmediate(part.GetComponent<Collider>()); part.GetComponent<Renderer>().sharedMaterial = palette[0];
            }
            Shape("Crystal", new Vector3(0, .27f, 0), new Vector3(.14f, .4f, .14f), Quaternion.Euler(0, 45, 0));
            Shape("Direction", new Vector3(0, .06f, .25f), new Vector3(.035f, .035f, .5f), Quaternion.identity);
            Shape("Arrow left", new Vector3(-.06f, .06f, .43f), new Vector3(.035f, .035f, .2f), Quaternion.Euler(0, -40, 0));
            Shape("Arrow right", new Vector3(.06f, .06f, .43f), new Vector3(.035f, .035f, .2f), Quaternion.Euler(0, 40, 0));
            renderers = GetComponentsInChildren<Renderer>(true);
            var text = new GameObject("Type"); text.transform.SetParent(transform, false); text.transform.localPosition = Vector3.up * .65f;
            label = text.AddComponent<TextMesh>(); label.font = font; label.fontSize = 48; label.characterSize = .018f;
            label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center; label.text = "Loot";
            if (font) text.GetComponent<Renderer>().sharedMaterial = font.material;
            if (interactive)
            { var hit = gameObject.AddComponent<SphereCollider>(); hit.center = Vector3.up * .3f; hit.radius = .22f; hit.isTrigger = true; }
            else
            { var hit = gameObject.AddComponent<BoxCollider>(); hit.center = Vector3.up * .25f; hit.size = new Vector3(.15f, .5f, .15f); }
        }
        internal void SetData(string room, DreamSpawnMarkerData data)
        {
            RoomId = room; MarkerId = data.id; kind = data.Kind;
            Types = data.Types; caption = data.Label;
            transform.localPosition = data.Point; transform.localRotation = Quaternion.Euler(0, data.yaw, 0);
            label.text = caption; label.color = colors[(int)kind].color;
            foreach (var renderer in renderers) renderer.sharedMaterial = colors[(int)kind];
        }
        private void LateUpdate()
        { if (label && GameCamera.instance) label.transform.rotation = GameCamera.instance.transform.rotation; }
        public float GetHoverOffset() => 0;
        public string GetHoverName() => "Dream Marker: " + caption;
        public string GetHoverText() => MarkerId == null ? "" : GetHoverName() + "\n" + DreamInteractionPrompt.Action(SorceryLocalizationKeys.Dreams.MarkerTypesHint);
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || gesture.Active || MarkerId == null || user != Player.m_localPlayer
                || !DreamRoomShowroom.Current || !DreamRoomShowroom.Current.Editing || UI.SorceryUI.GameplayBlocked) return false;
            // Wait for release: a long press must not cycle the type before opening its menu.
            gesture.Press(Time.realtimeSinceStartup,HoldSeconds);return true;
        }
        private void Update()
        {
            if(!gesture.Active)return;
            var player=Player.m_localPlayer;var editor=DreamRoomShowroom.Current;
            if(!player || !editor || !editor.Editing || player.GetHoverObject()!=gameObject
                || UI.SorceryUI.GameplayBlocked || InventoryGui.instance && InventoryGui.IsVisible()) {gesture.Reset();return;}
            var action=gesture.Tick(ZInput.GetButton(AbilityInteractionInput.Use)||ZInput.GetButton(AbilityInteractionInput.JoyUse),true,Time.realtimeSinceStartup);
            try
            {
                if(action==AbilityGestureAction.Tap)editor.Cycle(this);
                else if(action==AbilityGestureAction.Hold)DreamMarkerTypesUI.Open(this);
            }
            catch(Exception error) {gesture.Reset();Debug.LogError("[DreamShowroom] Marker edit failed: "+error);}
        }
        private void OnDisable()=>gesture.Reset();
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
