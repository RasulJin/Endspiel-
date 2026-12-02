using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam.Tests
{
    public class SmokeTests
    {
        [Test]
        public void ShaderAndPipelineLoad()
        {
            foreach (var name in new[] { "AshenGambit/AshenLit", "AshenGambit/Fx", "AshenGambit/Sky" })
            {
                var shader = Shader.Find(name);
                Assert.NotNull(shader, name);
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), name + " has compile errors");
            }
            Assert.IsInstanceOf<UniversalRenderPipelineAsset>(GraphicsSettings.currentRenderPipeline);
        }
    }
}
