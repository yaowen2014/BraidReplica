using NUnit.Framework;
using UnityEditor;

[TestFixture]
public sealed class RewindStateGenerationIntegrityTests
{
    [Test]
    public void EveryDeclaredRewindStateTypeHasAGeneratedRuntimeChannel()
    {
        var declaredTypes = TypeCache.GetTypesWithAttribute<RewindStateAttribute>();

        Assert.That(declaredTypes, Is.Not.Empty);
        for (var i = 0; i < declaredTypes.Count; i++)
        {
            var declaredType = declaredTypes[i];
            Assert.That(
                typeof(IRewindEntityStateChannel).IsAssignableFrom(declaredType),
                Is.True,
                $"{declaredType.FullName} has [RewindState] but no generated IRewindEntityStateChannel implementation. " +
                "Run Tools/Time Rewind/Generate Declarative State Channels and commit its output.");
        }
    }
}
