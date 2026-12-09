using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Nodin.Editor.Tests
{
    public sealed class ReferenceControlsTests
    {
        [TestCase(nameof(ReferenceControlsFixture.clips), 1)]
        [TestCase(nameof(ReferenceControlsFixture.clips), 3)]
        [TestCase(nameof(ReferenceControlsFixture.clipArray), 3)]
        public void ReferenceDropAppendsInOrderAndSupportsUndo(string path, int amount)
        {
            var first = ScriptableObject.CreateInstance<ReferenceControlsFixture>();
            var second = ScriptableObject.CreateInstance<ReferenceControlsFixture>();
            var clips = Enumerable.Range(0, amount + 2)
                .Select(index => AudioClip.Create($"Clip {index}", 64, 1, 44100, false)).ToArray();
            try
            {
                first.clips.Add(clips[0]);
                second.clips.Add(clips[1]);
                first.clipArray = new[] { clips[0] };
                second.clipArray = new[] { clips[1] };
                using var serialized = new SerializedObject(new Object[] { first, second });
                using var tree = NodinPropertyTree.Create(serialized);
                var node = tree.GetPropertyAtUnityPath(path);
                var dropped = clips.Skip(2).ToArray();

                Undo.IncrementCurrentGroup();
                NodinCollections.AppendDroppedReferences(node, serialized.FindProperty(path), dropped);

                IEnumerable<AudioClip> Read(ReferenceControlsFixture fixture) =>
                    path == nameof(ReferenceControlsFixture.clips) ? fixture.clips : fixture.clipArray;
                Assert.That(Read(first), Is.EqualTo(dropped.Prepend(clips[0]).ToArray()));
                Assert.That(Read(second), Is.EqualTo(dropped.Prepend(clips[1]).ToArray()));

                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(Read(first), Is.EqualTo(new[] { clips[0] }));
                Assert.That(Read(second), Is.EqualTo(new[] { clips[1] }));
            }
            finally
            {
                Undo.ClearUndo(first);
                Undo.ClearUndo(second);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
                foreach (var clip in clips)
                    Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void ReplacingMixedManagedTypesPreservesExistingValuesAndSupportsUndo()
        {
            var unchanged = ScriptableObject.CreateInstance<ReferenceControlsFixture>();
            var replaced = ScriptableObject.CreateInstance<ReferenceControlsFixture>();
            var empty = ScriptableObject.CreateInstance<ReferenceControlsFixture>();
            try
            {
                unchanged.reference = new ReferenceControlsFixture.Preferred { Number = 17 };
                replaced.reference = new ReferenceControlsFixture.Other();
                using var serialized = new SerializedObject(new Object[] { unchanged, replaced, empty });
                using var tree = NodinPropertyTree.Create(serialized);
                var node = tree.GetPropertyAtUnityPath(nameof(ReferenceControlsFixture.reference));

                node.ApplyManagedReferenceType(typeof(ReferenceControlsFixture.Preferred), null);

                Assert.That(((ReferenceControlsFixture.Preferred)unchanged.reference).Number, Is.EqualTo(17));
                Assert.That(replaced.reference, Is.TypeOf<ReferenceControlsFixture.Preferred>());
                Assert.That(empty.reference, Is.TypeOf<ReferenceControlsFixture.Preferred>());
                Assert.That(replaced.reference, Is.Not.SameAs(empty.reference));

                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(((ReferenceControlsFixture.Preferred)unchanged.reference).Number, Is.EqualTo(17));
                Assert.That(replaced.reference, Is.TypeOf<ReferenceControlsFixture.Other>());
                Assert.That(empty.reference, Is.Null);
            }
            finally
            {
                Undo.ClearUndo(unchanged);
                Undo.ClearUndo(replaced);
                Undo.ClearUndo(empty);
                Object.DestroyImmediate(unchanged);
                Object.DestroyImmediate(replaced);
                Object.DestroyImmediate(empty);
            }
        }
    }

    public sealed class ReferenceControlsFixture : ScriptableObject
    {
        public List<AudioClip> clips = new();
        public AudioClip[] clipArray = Array.Empty<AudioClip>();

        [SerializeReference]
        public IReference reference;

        public interface IReference { }

        [Serializable]
        public sealed class Preferred : IReference
        {
            public int Number;
        }

        [Serializable]
        public sealed class Other : IReference { }
    }
}
