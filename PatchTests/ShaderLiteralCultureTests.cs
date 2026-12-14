using System.Globalization;
using Fuse;
using NUnit.Framework;
using Stride.Core.Mathematics;

namespace PatchTests;

[TestFixture]
public class ShaderLiteralCultureTests
{
    [TestCase("de-DE")]
    [TestCase("fr-FR")]
    [TestCase("en-US")]
    public void ShaderConstantsUseDecimalPoints(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Multiple(() =>
            {
                Assert.That(TypeHelpers.GetDefaultForType(0.5f), Is.EqualTo("0.5"));
                Assert.That(TypeHelpers.GetDefaultForType(new Vector2(0.25f, -0.5f)), Is.EqualTo("float2(0.25,-0.5)"));
                Assert.That(TypeHelpers.GetDefaultForType(new Vector3(0.001f)), Is.EqualTo("float3(0.001,0.001,0.001)"));
                Assert.That(TypeHelpers.GetDefaultForType(new Vector4(0.125f)), Is.EqualTo("float4(0.125,0.125,0.125,0.125)"));
                Assert.That(TypeHelpers.GetDefaultForType(new Color4(0.5f, 0.25f, 0.125f, 1f)), Is.EqualTo("float4(0.5,0.25,0.125,1)"));
            });
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
