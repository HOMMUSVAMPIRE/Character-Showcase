using System.Collections;
using MeridianMotion.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.UI
{
    /// <summary>
    /// Tests of the HUD widget placer (HUDWidget): it makes its prefab on the default canvas, anchored where it says,
    /// hidden unless Shown At Start; SetShown shows and hides it.
    /// </summary>
    [Category(TestArea.UI)]
    public class HUDWidgetTests : UITestsBase
    {
        [UnityTest]
        public IEnumerator ItMakesItsWidgetOnTheDefaultCanvas_Hidden_AndSetShownShowsIt()
        {
            var prefab = Track(new GameObject("Widget", typeof(RectTransform)));
            prefab.SetActive(false);
            var widget = Track(new GameObject("HUD Widget")).AddComponent<HUDWidget>();
            widget.Prefab = prefab;
            widget.Anchor = new Vector2(0.5f, 0.5f);
            yield return null;
            Assert.That(widget.Instance, Is.Not.Null, "It should make its widget.");
            Assert.That(widget.Instance.transform.parent, Is.SameAs(manager.defaultCanvas));
            Assert.That(((RectTransform)widget.Instance.transform).anchorMin, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(widget.Instance.activeSelf, Is.False, "Hidden at first.");
            widget.SetShown(true);
            Assert.That(widget.Instance.activeSelf, Is.True);
            widget.SetShown(false);
            Assert.That(widget.Instance.activeSelf, Is.False);
        }
    }
}
