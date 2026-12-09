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
        [TestCase(nameof(ReferenceControlsFixture.clips), 0, 1)]
        [TestCase(nameof(ReferenceControlsFixture.clips), 1, 3)]
        [TestCase(nameof(ReferenceControlsFixture.clipArray), 1, 3)]
        [TestCase(nameof(ReferenceControlsFixture.clipArray), 2, 1)]
        public void ReferenceDropInsertsInOrderAndSupportsUndo(string path, int index, int amount)
        {
            var first = ScriptableObject.CreateInstance<ReferenceControlsFixture>();
            var second = ScriptableObject.CreateInstance<ReferenceControlsFixture>();
            var clips = Enumerable.Range(0, amount + 4)
                .Select(number => AudioClip.Create($"Clip {number}", 64, 1, 44100, false)).ToArray();
            try
            {
                var firstOriginal = new[] { clips[0], clips[1] };
                var secondOriginal = new[] { clips[2], clips[3] };
                first.clips.AddRange(firstOriginal);
                second.clips.AddRange(secondOriginal);
                first.clipArray = firstOriginal;
                second.clipArray = secondOriginal;
                using var serialized = new SerializedObject(new Object[] { first, second });
                using var tree = NodinPropertyTree.Create(serialized);
                var node = tree.GetPropertyAtUnityPath(path);
                var dropped = clips.Skip(4).ToArray();

                Undo.IncrementCurrentGroup();
                NodinCollections.InsertDroppedReferences(node, serialized.FindProperty(path), index, dropped);

                IEnumerable<AudioClip> Read(ReferenceControlsFixture fixture) =>
                    path == nameof(ReferenceControlsFixture.clips) ? fixture.clips : fixture.clipArray;
                Assert.That(Read(first), Is.EqualTo(firstOriginal.Take(index).Concat(dropped).Concat(firstOriginal.Skip(index))));
                Assert.That(Read(second), Is.EqualTo(secondOriginal.Take(index).Concat(dropped).Concat(secondOriginal.Skip(index))));
                if (path == nameof(ReferenceControlsFixture.clipArray))
                {
                    Assert.That(first.InsertedClipIndices, Is.EqualTo(Enumerable.Range(index, amount)));
                    Assert.That(second.InsertedClipIndices, Is.EqualTo(Enumerable.Range(index, amount)));
                }

                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(Read(first), Is.EqualTo(firstOriginal));
                Assert.That(Read(second), Is.EqualTo(secondOriginal));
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
        [OnCollectionChanged(after: nameof(RecordClipArrayEdit))]
        public AudioClip[] clipArray = Array.Empty<AudioClip>();
        public readonly List<int> InsertedClipIndices = new();

        private void RecordClipArrayEdit(CollectionChangeInfo change, AudioClip[] collection) =>
            InsertedClipIndices.Add(change.Index);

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
