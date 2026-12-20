using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace Zaffre.UI
{
    /// <summary>
    /// Makes the links of an <see cref="MsdfText"/> (&lt;link=name&gt;...&lt;/link&gt;) clickable: a click on one calls <see cref="Clicked"/> with its name.
    /// The text must be a raycast target. Clicks outside links go on to the parents, so a text in a button stays clickable as the button.
    /// </summary>
    [RequireComponent(typeof(MsdfText))]
    [AddComponentMenu("UI/Msdf Links")]
    public sealed class MsdfLinks : MonoBehaviour, IPointerClickHandler
    {
        [Serializable]
        public sealed class LinkEvent : UnityEvent<string>
        {
        }

        [SerializeField] LinkEvent clicked = new();

        MsdfText _text;

        public LinkEvent Clicked => clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_text == null)
                _text = GetComponent<MsdfText>();
            if (_text.TryGetLink(eventData.position, eventData.pressEventCamera, out var link))
            {
                clicked.Invoke(link);
                return;
            }
            // Not on a link: the click belongs to whatever is under the text
            var parent = transform.parent != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(transform.parent.gameObject) : null;
            if (parent != null)
                ExecuteEvents.Execute(parent, eventData, ExecuteEvents.pointerClickHandler);
        }
    }
}
