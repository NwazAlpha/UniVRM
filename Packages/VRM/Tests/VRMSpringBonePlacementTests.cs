using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace VRM
{
    public class VRMSpringBonePlacementTests
    {
        [Test]
        public void DefaultOverloadUsesSecondaryHostAndPreservesSourceIndex()
        {
            var root = new GameObject("root");
            var bone = CreateChild(root.transform, "bone");
            try
            {
                var animation = CreateAnimation(
                    CreateBoneGroup("default", new[] { 1 }));

                VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone), animation);

                var secondary = root.transform.Find("secondary");
                Assert.That(secondary, Is.Not.Null);
                var spring = secondary.GetComponent<VRMSpringBone>();
                Assert.That(spring, Is.Not.Null);
                Assert.That(spring.ImportedGroupIndex, Is.EqualTo(0));
                Assert.That(spring.RootBones.Single(), Is.EqualTo(bone));
                Assert.That(bone.GetComponent<VRMSpringBone>(), Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void FirstRootBonePlacementUsesSourceOrderNotHierarchyOrder()
        {
            var root = new GameObject("root");
            var hierarchyFirst = CreateChild(root.transform, "hierarchy-first");
            var hierarchySecond = CreateChild(root.transform, "hierarchy-second");
            try
            {
                var animation = CreateAnimation(
                    CreateBoneGroup("source-second", new[] { 2 }),
                    CreateBoneGroup("source-first", new[] { 1 }));

                VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, hierarchyFirst, 2, hierarchySecond),
                    animation,
                    Vrm0SpringBoneComponentPlacement.FirstRootBone);

                var firstSpring = hierarchyFirst.GetComponent<VRMSpringBone>();
                var secondSpring = hierarchySecond.GetComponent<VRMSpringBone>();
                Assert.That(firstSpring, Is.Not.Null);
                Assert.That(secondSpring, Is.Not.Null);
                Assert.That(firstSpring.ImportedGroupIndex, Is.EqualTo(1));
                Assert.That(secondSpring.ImportedGroupIndex, Is.EqualTo(0));
                Assert.That(root.transform.Find("secondary"), Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void FirstRootBonePlacementSupportsMultipleRootsAndColliders()
        {
            var root = new GameObject("root");
            var firstRoot = CreateChild(root.transform, "first-root");
            var secondRoot = CreateChild(root.transform, "second-root");
            var colliderHost = CreateChild(root.transform, "collider-host");
            try
            {
                var animation = CreateAnimation(
                    CreateBoneGroup("multi-root", new[] { 1, 2 }, colliderGroups: new[] { 0 }));
                animation.colliderGroups.Add(new glTF_VRM_SecondaryAnimationColliderGroup
                {
                    node = 3,
                    colliders = new List<glTF_VRM_SecondaryAnimationCollider>
                    {
                        new glTF_VRM_SecondaryAnimationCollider
                        {
                            offset = new Vector3(0.1f, 0.2f, 0.3f),
                            radius = 0.25f,
                        },
                    },
                });

                VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, firstRoot, 2, secondRoot, 3, colliderHost),
                    animation,
                    Vrm0SpringBoneComponentPlacement.FirstRootBone);

                var spring = firstRoot.GetComponent<VRMSpringBone>();
                Assert.That(spring, Is.Not.Null);
                Assert.That(spring.RootBones, Is.EqualTo(new[] { firstRoot, secondRoot }));
                Assert.That(spring.ColliderGroups, Has.Length.EqualTo(1));
                Assert.That(spring.ColliderGroups[0].transform, Is.EqualTo(colliderHost));
                Assert.That(spring.ColliderGroups[0].Colliders[0].Radius, Is.EqualTo(0.25f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ExportSortsOnlyCompleteImportedMetadata()
        {
            var root = new GameObject("root");
            var hierarchyFirst = CreateChild(root.transform, "hierarchy-first");
            var hierarchySecond = CreateChild(root.transform, "hierarchy-second");
            try
            {
                var animation = CreateAnimation(
                    CreateBoneGroup("source-second", new[] { 2 }),
                    CreateBoneGroup("source-first", new[] { 1 }));
                VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, hierarchyFirst, 2, hierarchySecond),
                    animation,
                    Vrm0SpringBoneComponentPlacement.FirstRootBone);

                var exported = new List<glTF_VRM_SecondaryAnimationGroup>();
                VRMSpringUtility.ExportSecondary(
                    root.transform,
                    new List<Transform> { root.transform, hierarchyFirst, hierarchySecond },
                    _ => { },
                    exported.Add);

                Assert.That(exported.Select(x => x.comment), Is.EqualTo(new[] { "source-second", "source-first" }));
                Assert.That(exported.Select(x => x.bones.Single()), Is.EqualTo(new[] { 2, 1 }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ExportRejectsMixedDuplicateGapAndInvalidMetadata()
        {
            var root = new GameObject("root");
            var first = CreateChild(root.transform, "first");
            var second = CreateChild(root.transform, "second");
            try
            {
                var firstSpring = AddSpring(first, first, "first");
                var secondSpring = AddSpring(second, second, "second");
                var nodes = new List<Transform> { root.transform, first, second };

                SetImportedGroupIndex(firstSpring, 0);
                SetImportedGroupIndex(secondSpring, -1);
                var mixedColliderOutput = new List<glTF_VRM_SecondaryAnimationColliderGroup>();
                var mixedSpringOutput = new List<glTF_VRM_SecondaryAnimationGroup>();
                var mixedException = Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.ExportSecondary(
                    root.transform,
                    nodes,
                    mixedColliderOutput.Add,
                    mixedSpringOutput.Add));
                Assert.That(mixedException.Message, Does.Contain("metadata"), "mixed metadata");
                Assert.That(mixedColliderOutput, Is.Empty);
                Assert.That(mixedSpringOutput, Is.Empty);

                SetImportedGroupIndex(secondSpring, 0);
                AssertExportThrows(root.transform, nodes, "duplicate metadata");

                SetImportedGroupIndex(secondSpring, 2);
                AssertExportThrows(root.transform, nodes, "gapped metadata");

                SetImportedGroupIndex(secondSpring, -2);
                AssertExportThrows(root.transform, nodes, "invalid metadata");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ExportDoesNotInvokeCallbacksBeforeLaterItemValidates()
        {
            var root = new GameObject("root");
            var early = CreateChild(root.transform, "early");
            var late = CreateChild(root.transform, "late");
            try
            {
                var earlyCollider = early.gameObject.AddComponent<VRMSpringBoneColliderGroup>();
                earlyCollider.Colliders = new[]
                {
                    new VRMSpringBoneColliderGroup.SphereCollider { Radius = 0.1f },
                };
                AddSpring(early, early, "early");
                var lateSpring = AddSpring(late, late, "late");
                lateSpring.RootBones = null;

                var colliderOutput = new List<glTF_VRM_SecondaryAnimationColliderGroup>();
                var springOutput = new List<glTF_VRM_SecondaryAnimationGroup>();
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.ExportSecondary(
                    root.transform,
                    new List<Transform> { root.transform, early, late },
                    colliderOutput.Add,
                    springOutput.Add));

                Assert.That(colliderOutput, Is.Empty);
                Assert.That(springOutput, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ExportDoesNotInvokeCallbacksBeforeLaterReferenceValidates()
        {
            var root = new GameObject("root");
            var early = CreateChild(root.transform, "early");
            var late = CreateChild(root.transform, "late");
            var outside = new GameObject("outside");
            try
            {
                var earlyCollider = early.gameObject.AddComponent<VRMSpringBoneColliderGroup>();
                earlyCollider.Colliders = new[]
                {
                    new VRMSpringBoneColliderGroup.SphereCollider { Radius = 0.1f },
                };
                AddSpring(early, early, "early");
                var lateSpring = AddSpring(late, late, "late");
                lateSpring.ColliderGroups = new[] { outside.AddComponent<VRMSpringBoneColliderGroup>() };

                var colliderOutput = new List<glTF_VRM_SecondaryAnimationColliderGroup>();
                var springOutput = new List<glTF_VRM_SecondaryAnimationGroup>();
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.ExportSecondary(
                    root.transform,
                    new List<Transform> { root.transform, early, late },
                    colliderOutput.Add,
                    springOutput.Add));

                Assert.That(colliderOutput, Is.Empty);
                Assert.That(springOutput, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(outside);
            }
        }

        [Test]
        public void LoadRejectsNullAndInactiveInputs()
        {
            var root = new GameObject("root");
            var bone = CreateChild(root.transform, "bone");
            var animation = CreateAnimation(CreateBoneGroup("group", new[] { 1 }));
            try
            {
                Assert.Throws<ArgumentNullException>(() => VRMSpringUtility.LoadSecondary(null, Lookup(1, bone), animation));
                Assert.Throws<ArgumentNullException>(() => VRMSpringUtility.LoadSecondary(root.transform, null, animation));
                Assert.Throws<ArgumentNullException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone), null));

                root.SetActive(false);
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone), animation));
                root.SetActive(true);

                bone.gameObject.SetActive(false);
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone), animation));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void LoadRejectsMissingOutsideAndThrowingNodeLookups()
        {
            var root = new GameObject("root");
            var outside = new GameObject("outside");
            try
            {
                var animation = CreateAnimation(CreateBoneGroup("group", new[] { 1 }));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, MissingLookup, animation));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, outside.transform), animation));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, ThrowingLookup, animation));
                Assert.That(root.transform.Find("secondary"), Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(outside);
            }
        }

        [Test]
        public void LoadRejectsMalformedColliderAndOverlapInputs()
        {
            var root = new GameObject("root");
            var colliderHost = CreateChild(root.transform, "collider-host");
            try
            {
                var nullGroup = CreateAnimation(CreateBoneGroup("group", new[] { 1 }));
                nullGroup.colliderGroups.Add(null);
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, colliderHost), nullGroup));

                var nullColliders = CreateAnimation(CreateBoneGroup("group", new[] { 1 }));
                nullColliders.colliderGroups.Add(new glTF_VRM_SecondaryAnimationColliderGroup { node = 1, colliders = null });
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, colliderHost), nullColliders));

                var badRadius = CreateAnimation(CreateBoneGroup("group", new[] { 1 }));
                badRadius.colliderGroups.Add(new glTF_VRM_SecondaryAnimationColliderGroup
                {
                    node = 1,
                    colliders = new List<glTF_VRM_SecondaryAnimationCollider>
                    {
                        new glTF_VRM_SecondaryAnimationCollider { radius = 0 },
                    },
                });
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, colliderHost), badRadius));

                var overlapping = CreateAnimation(CreateBoneGroup("group", new[] { 1 }));
                overlapping.colliderGroups.Add(new glTF_VRM_SecondaryAnimationColliderGroup
                {
                    node = 1,
                    colliders = new List<glTF_VRM_SecondaryAnimationCollider>
                    {
                        new glTF_VRM_SecondaryAnimationCollider { radius = 0.1f },
                    },
                });
                overlapping.colliderGroups.Add(new glTF_VRM_SecondaryAnimationColliderGroup
                {
                    node = 1,
                    colliders = new List<glTF_VRM_SecondaryAnimationCollider>
                    {
                        new glTF_VRM_SecondaryAnimationCollider { radius = 0.1f },
                    },
                });
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, colliderHost), overlapping));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void LoadRejectsUnsafeBoneAndReferenceInputs()
        {
            var root = new GameObject("root");
            var bone = CreateChild(root.transform, "bone");
            var other = CreateChild(root.transform, "other");
            try
            {
                var duplicateRoots = CreateAnimation(CreateBoneGroup("duplicate", new[] { 1, 1 }));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone), duplicateRoots));

                var invalidCenter = CreateAnimation(CreateBoneGroup("center", new[] { 1 }, center: 3));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone, 2, other), invalidCenter));

                var invalidColliderReference = CreateAnimation(CreateBoneGroup("reference", new[] { 1 }, colliderGroups: new[] { 0 }));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone), invalidColliderReference));

                var duplicateColliderReference = CreateAnimation(CreateBoneGroup("reference", new[] { 1 }, colliderGroups: new[] { 0, 0 }));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(root.transform, Lookup(1, bone), duplicateColliderReference));

                var emptyFirstRoot = CreateAnimation(new glTF_VRM_SecondaryAnimationGroup());
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, bone),
                    emptyFirstRoot,
                    Vrm0SpringBoneComponentPlacement.FirstRootBone));

                var emptyFirstRootList = CreateAnimation();
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, bone),
                    emptyFirstRootList,
                    Vrm0SpringBoneComponentPlacement.FirstRootBone));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void LoadRejectsUnsafeExistingHostsAndOverlappingPlacement()
        {
            var root = new GameObject("root");
            var bone = CreateChild(root.transform, "bone");
            var second = CreateChild(root.transform, "second");
            try
            {
                var secondary = CreateChild(root.transform, "secondary");
                secondary.gameObject.AddComponent<VRMFirstPerson>();
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, bone),
                    CreateAnimation(CreateBoneGroup("group", new[] { 1 }))));
                UnityEngine.Object.DestroyImmediate(secondary.gameObject);

                var firstRootOverlap = CreateAnimation(
                    CreateBoneGroup("first", new[] { 1 }),
                    CreateBoneGroup("same-first", new[] { 1 }));
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, bone),
                    firstRootOverlap,
                    Vrm0SpringBoneComponentPlacement.FirstRootBone));

                var colliderSpringOverlap = CreateAnimation(CreateBoneGroup("same-host", new[] { 1 }));
                colliderSpringOverlap.colliderGroups.Add(new glTF_VRM_SecondaryAnimationColliderGroup
                {
                    node = 1,
                    colliders = new List<glTF_VRM_SecondaryAnimationCollider>
                    {
                        new glTF_VRM_SecondaryAnimationCollider { radius = 0.1f },
                    },
                });
                Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(1, bone),
                    colliderSpringOverlap,
                    Vrm0SpringBoneComponentPlacement.FirstRootBone));

                var invalidPlacement = CreateAnimation(CreateBoneGroup("invalid", new[] { 2 }));
                Assert.Throws<ArgumentOutOfRangeException>(() => VRMSpringUtility.LoadSecondary(
                    root.transform,
                    Lookup(2, second),
                    invalidPlacement,
                    (Vrm0SpringBoneComponentPlacement)999));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void NormalizerPreservesMappedHostIndexAndRuntimeFields()
        {
            var source = new GameObject("source");
            var sourceBone = CreateChild(source.transform, "bone");
            var sourceSecondary = CreateChild(source.transform, "secondary");
            var destination = new GameObject("destination");
            var destinationBone = CreateChild(destination.transform, "bone");
            var destinationSecondary = CreateChild(destination.transform, "secondary");
            try
            {
                var sourceSpring = AddSpring(sourceBone, sourceBone, "mapped");
                sourceSpring.m_updateType = VRMSpringBone.SpringBoneUpdateType.Manual;
                sourceSpring.UseRuntimeScalingSupport = true;
                sourceSpring.ExternalForce = new Vector3(1, 2, 3);
                SetImportedGroupIndex(sourceSpring, 7);

                var map = new Dictionary<Transform, Transform>
                {
                    [source.transform] = destination.transform,
                    [sourceBone] = destinationBone,
                    [sourceSecondary] = destinationSecondary,
                };
                var method = typeof(VRMBoneNormalizer).GetMethod(
                    "CopyVRMComponents",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(method, Is.Not.Null);
                method.Invoke(null, new object[] { source, destination, map });

                var copied = destinationBone.GetComponent<VRMSpringBone>();
                Assert.That(copied, Is.Not.Null);
                Assert.That(destinationSecondary.GetComponents<VRMSpringBone>(), Is.Empty);
                Assert.That(copied.ImportedGroupIndex, Is.EqualTo(7));
                Assert.That(copied.m_updateType, Is.EqualTo(VRMSpringBone.SpringBoneUpdateType.Manual));
                Assert.That(copied.UseRuntimeScalingSupport, Is.True);
                Assert.That(copied.ExternalForce, Is.EqualTo(new Vector3(1, 2, 3)));
                Assert.That(copied.RootBones.Single(), Is.EqualTo(destinationBone));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(destination);
            }
        }

        static Transform CreateChild(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        static VRMSpringBone AddSpring(Transform host, Transform rootBone, string comment)
        {
            var spring = host.gameObject.AddComponent<VRMSpringBone>();
            spring.m_comment = comment;
            spring.RootBones = new List<Transform> { rootBone };
            spring.m_hitRadius = 0.02f;
            return spring;
        }

        static glTF_VRM_SecondaryAnimation CreateAnimation(params glTF_VRM_SecondaryAnimationGroup[] groups)
        {
            return new glTF_VRM_SecondaryAnimation
            {
                boneGroups = groups.ToList(),
                colliderGroups = new List<glTF_VRM_SecondaryAnimationColliderGroup>(),
            };
        }

        static glTF_VRM_SecondaryAnimationGroup CreateBoneGroup(
            string comment,
            int[] bones,
            int center = -1,
            int[] colliderGroups = null)
        {
            return new glTF_VRM_SecondaryAnimationGroup
            {
                comment = comment,
                stiffiness = 1,
                dragForce = 0.2f,
                gravityDir = new Vector3(0, -1, 0),
                gravityPower = 0.1f,
                hitRadius = 0.02f,
                center = center,
                bones = bones,
                colliderGroups = colliderGroups ?? Array.Empty<int>(),
            };
        }

        static VRMSpringUtility.TryGetNode Lookup(params object[] entries)
        {
            var nodes = new Dictionary<int, Transform>();
            for (var index = 0; index < entries.Length; index += 2)
            {
                nodes[(int)entries[index]] = (Transform)entries[index + 1];
            }

            return (int nodeIndex, out Transform node) => nodes.TryGetValue(nodeIndex, out node);
        }

        static bool MissingLookup(int nodeIndex, out Transform node)
        {
            node = null;
            return false;
        }

        static bool ThrowingLookup(int nodeIndex, out Transform node)
        {
            node = null;
            throw new InvalidOperationException("synthetic lookup failure");
        }

        static void SetImportedGroupIndex(VRMSpringBone spring, int value)
        {
            var serialized = new SerializedObject(spring);
            var property = serialized.FindProperty("m_importedGroupIndex");
            Assert.That(property, Is.Not.Null);
            property.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void AssertExportThrows(
            Transform root,
            List<Transform> nodes,
            string assertionName)
        {
            var exception = Assert.Throws<InvalidOperationException>(() => VRMSpringUtility.ExportSecondary(
                root,
                nodes,
                _ => { },
                _ => { }));
            Assert.That(exception.Message, Does.Contain("metadata"), assertionName);
        }
    }
}
