using System.Collections;
using Aevareth.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Aevareth.Tests.PlayMode
{
    public sealed class BattleMonsterVisualPlaybackTests
    {
        [UnityTest]
        public IEnumerator SpriteRendererRetainsFacingThroughBreathingHitTintAndDisable()
        {
            var root = new GameObject("Canonical fighter playback", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var texture = new Texture2D(8, 8);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), new Vector2(.5f, 0));
            try
            {
                var image = root.GetComponent<Image>(); image.sprite = sprite;
                image.rectTransform.sizeDelta = new Vector2(180, 180);
                var child = new GameObject("Authored renderer", typeof(SpriteRenderer));
                child.transform.SetParent(root.transform, false);
                var renderer = child.GetComponent<SpriteRenderer>();
                var visual = root.AddComponent<BattleMonsterVisual>();
                visual.ConfigureRenderer(renderer); visual.SetFacing(true);
                yield return null;
                image.rectTransform.localScale = new Vector3(1.03f, .97f, 1);
                image.color = Color.red;
                yield return null;
                Assert.That(renderer.flipX, Is.True);
                Assert.That(renderer.color, Is.EqualTo(Color.red));
                Assert.That(renderer.transform.lossyScale.x, Is.GreaterThan(0));
                image.rectTransform.localScale = Vector3.one;
                image.color = Color.white;
                yield return null;
                Assert.That(renderer.flipX, Is.True);
                Assert.That(renderer.sprite, Is.SameAs(sprite));
                var previousScale = renderer.transform.localScale;
                image.rectTransform.sizeDelta = new Vector2(270, 180);
                image.rectTransform.pivot = new Vector2(.25f, .5f);
                yield return null;
                Assert.That(renderer.transform.localScale.x, Is.EqualTo(previousScale.x * 1.5f).Within(.001f));
                Assert.That(renderer.transform.localPosition.x, Is.EqualTo(270f * .25f).Within(.001f));
                root.SetActive(false);
                Assert.That(renderer.enabled, Is.False);
                root.SetActive(true);
                yield return null;
                Assert.That(renderer.enabled, Is.True);
                Assert.That(renderer.flipX, Is.True);
            }
            finally { Object.Destroy(root); Object.Destroy(sprite); Object.Destroy(texture); }
        }
    }
}
