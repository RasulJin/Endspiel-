using NUnit.Framework;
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
            Assert.NotNull(Shader.Find("AshenGambit/AshenLit"));
            Assert.IsInstanceOf<UniversalRenderPipelineAsset>(GraphicsSettings.currentRenderPipeline);
        }
    }
}
