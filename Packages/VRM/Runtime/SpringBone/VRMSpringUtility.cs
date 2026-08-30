using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF;
using UnityEngine;

namespace VRM
{
    public static class VRMSpringUtility
    {
        public static void ExportSecondary(Transform root, List<Transform> nodes,
            Action<glTF_VRM_SecondaryAnimationColliderGroup> addSecondaryColliderGroup,
            Action<glTF_VRM_SecondaryAnimationGroup> addSecondaryGroup)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }
            if (nodes == null)
            {
                throw new ArgumentNullException(nameof(nodes));
            }
            if (addSecondaryColliderGroup == null)
            {
                throw new ArgumentNullException(nameof(addSecondaryColliderGroup));
            }
            if (addSecondaryGroup == null)
            {
                throw new ArgumentNullException(nameof(addSecondaryGroup));
            }

            ValidateNodeList(nodes);
            var colliders = new List<VRMSpringBoneColliderGroup>();
            var colliderGroups = new List<glTF_VRM_SecondaryAnimationColliderGroup>();
            foreach (var transform in root.Traverse())
            {
                var vrmColliderGroup = transform.GetComponentOrNull<VRMSpringBoneColliderGroup>();
                if (vrmColliderGroup == null)
                {
                    continue;
                }

                ValidateColliderGroup(vrmColliderGroup, "export collider group");
                var index = nodes.IndexOf(vrmColliderGroup.transform);
                if (index == -1)
                {
                    throw new InvalidOperationException("VRM collider group host is not present in the export node list: " + vrmColliderGroup.name);
                }

                colliders.Add(vrmColliderGroup);
                var colliderGroup = new glTF_VRM_SecondaryAnimationColliderGroup
                {
                    node = index,
                    colliders = vrmColliderGroup.Colliders.Select(x => new glTF_VRM_SecondaryAnimationCollider
                    {
                        offset = x.Offset,
                        radius = x.Radius,
                    }).ToList(),
                };
                colliderGroups.Add(colliderGroup);
            }

            var springs = root.Traverse()
                .SelectMany(x => x.GetComponents<VRMSpringBone>())
                .Where(x => x != null)
                .ToList();
            var secondaryGroups = new List<glTF_VRM_SecondaryAnimationGroup>();
            foreach (var spring in GetExportOrder(springs))
            {
                if (spring.RootBones == null)
                {
                    throw new InvalidOperationException("VRM spring bone has null RootBones: " + spring.name);
                }

                var center = -1;
                if (spring.m_center != null)
                {
                    center = nodes.IndexOf(spring.m_center);
                    if (center < 0)
                    {
                        throw new InvalidOperationException("VRM spring bone center is not present in the export node list: " + spring.name);
                    }
                }

                var bones = new int[spring.RootBones.Count];
                for (var index = 0; index < spring.RootBones.Count; index++)
                {
                    var bone = spring.RootBones[index];
                    if (bone == null)
                    {
                        throw new InvalidOperationException("VRM spring bone has a null root bone: " + spring.name);
                    }

                    bones[index] = nodes.IndexOf(bone);
                    if (bones[index] < 0)
                    {
                        throw new InvalidOperationException("VRM spring bone root is not present in the export node list: " + bone.name);
                    }
                }

                var colliderGroupIndices = new List<int>();
                if (spring.ColliderGroups != null)
                {
                    foreach (var colliderGroup in spring.ColliderGroups)
                    {
                        if (colliderGroup == null)
                        {
                            throw new InvalidOperationException("VRM spring bone has a null collider-group reference: " + spring.name);
                        }

                        var colliderIndex = colliders.IndexOf(colliderGroup);
                        if (colliderIndex < 0)
                        {
                            throw new InvalidOperationException("VRM spring bone references a collider group outside the exported hierarchy: " + spring.name);
                        }
                        colliderGroupIndices.Add(colliderIndex);
                    }
                }

                secondaryGroups.Add(new glTF_VRM_SecondaryAnimationGroup
                {
                    comment = spring.m_comment,
                    center = center,
                    dragForce = spring.m_dragForce,
                    gravityDir = spring.m_gravityDir,
                    gravityPower = spring.m_gravityPower,
                    stiffiness = spring.m_stiffnessForce,
                    hitRadius = spring.m_hitRadius,
                    colliderGroups = colliderGroupIndices.ToArray(),
                    bones = bones,
                });
            }

            // Do not expose partially validated output. All source components,
            // DTOs, references, and imported-order metadata must be valid before
            // either caller callback can observe or retain an exported item.
            foreach (var colliderGroup in colliderGroups)
            {
                addSecondaryColliderGroup(colliderGroup);
            }
            foreach (var secondaryGroup in secondaryGroups)
            {
                addSecondaryGroup(secondaryGroup);
            }
        }

        /// <summary>
        /// Node getter. If not found, Never throw, return false.
        /// </summary>
        public delegate bool TryGetNode(int index, out Transform transform);

        public static void LoadSecondary(Transform root, TryGetNode tryGetNode,
            glTF_VRM_SecondaryAnimation secondaryAnimation)
        {
            LoadSecondary(root, tryGetNode, secondaryAnimation, Vrm0SpringBoneComponentPlacement.Secondary);
        }

        public static void LoadSecondary(Transform root, TryGetNode tryGetNode,
            glTF_VRM_SecondaryAnimation secondaryAnimation,
            Vrm0SpringBoneComponentPlacement placement)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }
            if (tryGetNode == null)
            {
                throw new ArgumentNullException(nameof(tryGetNode));
            }
            if (secondaryAnimation == null)
            {
                throw new ArgumentNullException(nameof(secondaryAnimation));
            }
            if (!root.gameObject.activeInHierarchy)
            {
                throw new InvalidOperationException("VRM spring-bone import root is inactive: " + root.name);
            }
            if (placement != Vrm0SpringBoneComponentPlacement.Secondary
                && placement != Vrm0SpringBoneComponentPlacement.FirstRootBone)
            {
                throw new ArgumentOutOfRangeException(nameof(placement), placement, "Unsupported VRM-0 spring-bone component placement.");
            }
            if (secondaryAnimation.colliderGroups == null)
            {
                throw new InvalidOperationException("VRM secondary animation colliderGroups is null.");
            }
            if (secondaryAnimation.boneGroups == null)
            {
                throw new InvalidOperationException("VRM secondary animation boneGroups is null.");
            }

            var existingSecondary = root.Find("secondary");
            if (existingSecondary != null)
            {
                ValidateHost(existingSecondary, root, "secondary host");
            }

            var colliderPlans = new List<ColliderLoadPlan>();
            var colliderHosts = new HashSet<Transform>();
            for (var index = 0; index < secondaryAnimation.colliderGroups.Count; index++)
            {
                var source = secondaryAnimation.colliderGroups[index];
                if (source == null)
                {
                    throw new InvalidOperationException("VRM secondary animation contains a null collider group at source index " + index + ".");
                }

                var node = ResolveNode(root, tryGetNode, source.node, "collider group " + index);
                ValidateHost(node, root, "collider group " + index);
                if (!colliderHosts.Add(node))
                {
                    throw new InvalidOperationException("VRM secondary animation collider groups overlap at node index " + source.node + ".");
                }
                ValidateSourceColliders(source, index);
                colliderPlans.Add(new ColliderLoadPlan(source, node));
            }

            var bonePlans = new List<BoneLoadPlan>();
            var firstRootHosts = new HashSet<Transform>();
            for (var index = 0; index < secondaryAnimation.boneGroups.Count; index++)
            {
                var source = secondaryAnimation.boneGroups[index];
                if (source == null)
                {
                    throw new InvalidOperationException("VRM secondary animation contains a null bone group at source index " + index + ".");
                }
                if (source.bones == null)
                {
                    throw new InvalidOperationException("VRM secondary animation bone group has null bones at source index " + index + ".");
                }
                if (source.center < -1)
                {
                    throw new InvalidOperationException("VRM secondary animation has an invalid center index at source index " + index + ".");
                }

                var roots = new List<Transform>();
                var rootsInGroup = new HashSet<Transform>();
                foreach (var nodeIndex in source.bones)
                {
                    var node = ResolveNode(root, tryGetNode, nodeIndex, "bone group " + index);
                    if (!rootsInGroup.Add(node))
                    {
                        throw new InvalidOperationException("VRM secondary animation bone group overlaps a root bone at source index " + index + ".");
                    }
                    roots.Add(node);
                }

                Transform center = null;
                if (source.center != -1)
                {
                    center = ResolveNode(root, tryGetNode, source.center, "bone group center " + index);
                }

                Transform host = existingSecondary;
                if (placement == Vrm0SpringBoneComponentPlacement.FirstRootBone)
                {
                    if (roots.Count == 0)
                    {
                        throw new InvalidOperationException("FirstRootBone placement requires at least one root bone at source index " + index + ".");
                    }

                    host = roots[0];
                    ValidateHost(host, root, "first root-bone host at source index " + index);
                    if (!firstRootHosts.Add(host))
                    {
                        throw new InvalidOperationException("VRM secondary animation spring groups overlap on first root-bone host at source index " + index + ".");
                    }
                    if (colliderHosts.Contains(host))
                    {
                        throw new InvalidOperationException("VRM secondary animation spring and collider groups overlap on host " + host.name + ".");
                    }
                }

                var colliderIndices = ValidateColliderReferences(source.colliderGroups, colliderPlans.Count, index);
                bonePlans.Add(new BoneLoadPlan(index, source, host, center, roots, colliderIndices));
            }

            if (placement == Vrm0SpringBoneComponentPlacement.FirstRootBone && bonePlans.Count == 0)
            {
                throw new InvalidOperationException("FirstRootBone placement requires at least one bone group.");
            }

            // All source, host, hierarchy, overlap, and existing-component checks
            // complete before any component or GameObject is removed or created.
            RemoveExistingComponents(root);

            Transform secondary = existingSecondary;
            if (placement == Vrm0SpringBoneComponentPlacement.Secondary && secondary == null)
            {
                secondary = new GameObject("secondary").transform;
                secondary.SetParent(root, false);
            }

            var loadedColliders = new List<VRMSpringBoneColliderGroup>();
            foreach (var plan in colliderPlans)
            {
                var vrmGroup = plan.Host.gameObject.AddComponent<VRMSpringBoneColliderGroup>();
                vrmGroup.Colliders = plan.Source.colliders.Select(x => new VRMSpringBoneColliderGroup.SphereCollider
                {
                    Offset = x.offset,
                    Radius = x.radius,
                }).ToArray();
                loadedColliders.Add(vrmGroup);
            }

            foreach (var plan in bonePlans)
            {
                var host = placement == Vrm0SpringBoneComponentPlacement.Secondary ? secondary : plan.Host;
                var vrmBoneGroup = host.gameObject.AddComponent<VRMSpringBone>();
                vrmBoneGroup.SetImportedGroupIndex(plan.SourceIndex);
                vrmBoneGroup.m_center = plan.Center;
                vrmBoneGroup.m_comment = plan.Source.comment;
                vrmBoneGroup.m_dragForce = plan.Source.dragForce;
                vrmBoneGroup.m_gravityDir = plan.Source.gravityDir;
                vrmBoneGroup.m_gravityPower = plan.Source.gravityPower;
                vrmBoneGroup.m_hitRadius = plan.Source.hitRadius;
                vrmBoneGroup.m_stiffnessForce = plan.Source.stiffiness;
                vrmBoneGroup.RootBones = plan.RootBones;

                if (plan.ColliderIndices.Length > 0)
                {
                    vrmBoneGroup.ColliderGroups = plan.ColliderIndices.Select(x => loadedColliders[x]).ToArray();
                }
            }

            if (placement == Vrm0SpringBoneComponentPlacement.Secondary && bonePlans.Count == 0)
            {
                secondary.gameObject.AddComponent<VRMSpringBone>();
            }
        }

        private static List<VRMSpringBone> GetExportOrder(IList<VRMSpringBone> springs)
        {
            var unsetCount = springs.Count(x => x.ImportedGroupIndex < 0);
            if (springs.Any(x => x.ImportedGroupIndex < -1))
            {
                throw new InvalidOperationException("VRM spring-bone imported group metadata contains a negative value other than -1.");
            }
            if (unsetCount == springs.Count)
            {
                return springs.ToList();
            }
            if (unsetCount != 0)
            {
                throw new InvalidOperationException("VRM spring-bone export has mixed imported group metadata.");
            }

            var ordered = springs.OrderBy(x => x.ImportedGroupIndex).ToList();
            for (var index = 0; index < ordered.Count; index++)
            {
                if (ordered[index].ImportedGroupIndex != index)
                {
                    throw new InvalidOperationException("VRM spring-bone imported group metadata must be complete and contiguous.");
                }
            }
            return ordered;
        }

        private static void ValidateNodeList(IList<Transform> nodes)
        {
            var seen = new HashSet<Transform>();
            foreach (var node in nodes)
            {
                if (node == null || !seen.Add(node))
                {
                    throw new InvalidOperationException("VRM export node list contains a null or duplicate transform.");
                }
            }
        }

        private static Transform ResolveNode(Transform root, TryGetNode tryGetNode, int index, string context)
        {
            if (index < 0)
            {
                throw new InvalidOperationException("VRM secondary animation has an invalid node index for " + context + ".");
            }

            Transform node;
            bool resolved;
            try
            {
                resolved = tryGetNode(index, out node);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException("VRM secondary animation node lookup failed for " + context + ".", exception);
            }

            if (!resolved || node == null)
            {
                throw new InvalidOperationException("VRM secondary animation node is missing for " + context + " at source index " + index + ".");
            }
            if (!IsUnderRoot(root, node))
            {
                throw new InvalidOperationException("VRM secondary animation node is outside the imported root for " + context + ".");
            }
            if (!node.gameObject.activeInHierarchy)
            {
                throw new InvalidOperationException("VRM secondary animation node is inactive for " + context + ".");
            }
            return node;
        }

        private static bool IsUnderRoot(Transform root, Transform candidate)
        {
            for (var current = candidate; current != null; current = current.parent)
            {
                if (current == root)
                {
                    return true;
                }
            }
            return false;
        }

        private static void ValidateHost(Transform host, Transform root, string context)
        {
            if (host == null || !IsUnderRoot(root, host))
            {
                throw new InvalidOperationException("VRM spring-bone host is missing or outside the imported root for " + context + ".");
            }
            if (!host.gameObject.activeInHierarchy)
            {
                throw new InvalidOperationException("VRM spring-bone host is inactive for " + context + ".");
            }

            foreach (var behaviour in host.GetComponents<MonoBehaviour>())
            {
                if (behaviour == null)
                {
                    throw new InvalidOperationException("VRM spring-bone host has an unresolved MonoBehaviour for " + context + ".");
                }
                if (behaviour is VRMSpringBone || behaviour is VRMSpringBoneColliderGroup)
                {
                    continue;
                }
                throw new InvalidOperationException("VRM spring-bone host already has an unrelated MonoBehaviour for " + context + ": " + behaviour.GetType().FullName + ".");
            }
        }

        private static void ValidateSourceColliders(glTF_VRM_SecondaryAnimationColliderGroup source, int index)
        {
            if (source.colliders == null)
            {
                throw new InvalidOperationException("VRM secondary animation collider group has null colliders at source index " + index + ".");
            }
            foreach (var collider in source.colliders)
            {
                if (collider == null || !IsFinite(collider.radius) || collider.radius <= 0
                    || !IsFinite(collider.offset.x) || !IsFinite(collider.offset.y) || !IsFinite(collider.offset.z))
                {
                    throw new InvalidOperationException("VRM secondary animation contains a malformed collider at source index " + index + ".");
                }
            }
        }

        private static int[] ValidateColliderReferences(int[] references, int colliderCount, int groupIndex)
        {
            if (references == null)
            {
                return Array.Empty<int>();
            }

            var result = new int[references.Length];
            var seen = new HashSet<int>();
            for (var index = 0; index < references.Length; index++)
            {
                var reference = references[index];
                if (reference < 0 || reference >= colliderCount || !seen.Add(reference))
                {
                    throw new InvalidOperationException("VRM secondary animation has an invalid or overlapping collider reference at source index " + groupIndex + ".");
                }
                result[index] = reference;
            }
            return result;
        }

        private static void ValidateColliderGroup(VRMSpringBoneColliderGroup group, string context)
        {
            if (group.Colliders == null)
            {
                throw new InvalidOperationException("VRM collider group has null colliders: " + context);
            }
            foreach (var collider in group.Colliders)
            {
                if (collider == null || !IsFinite(collider.Radius) || collider.Radius <= 0
                    || !IsFinite(collider.Offset.x) || !IsFinite(collider.Offset.y) || !IsFinite(collider.Offset.z))
                {
                    throw new InvalidOperationException("VRM collider group contains malformed collider data: " + context);
                }
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void RemoveExistingComponents(Transform root)
        {
            var springBones = root.GetComponentsInChildren<VRMSpringBone>(true);
            var colliderGroups = root.GetComponentsInChildren<VRMSpringBoneColliderGroup>(true);
            foreach (var component in springBones.Cast<Component>().Concat(colliderGroups))
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(component);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(component);
                }
            }
        }

        private sealed class ColliderLoadPlan
        {
            public ColliderLoadPlan(glTF_VRM_SecondaryAnimationColliderGroup source, Transform host)
            {
                Source = source;
                Host = host;
            }

            public glTF_VRM_SecondaryAnimationColliderGroup Source { get; private set; }
            public Transform Host { get; private set; }
        }

        private sealed class BoneLoadPlan
        {
            public BoneLoadPlan(int sourceIndex, glTF_VRM_SecondaryAnimationGroup source,
                Transform host, Transform center, List<Transform> rootBones, int[] colliderIndices)
            {
                SourceIndex = sourceIndex;
                Source = source;
                Host = host;
                Center = center;
                RootBones = rootBones;
                ColliderIndices = colliderIndices;
            }

            public int SourceIndex { get; private set; }
            public glTF_VRM_SecondaryAnimationGroup Source { get; private set; }
            public Transform Host { get; private set; }
            public Transform Center { get; private set; }
            public List<Transform> RootBones { get; private set; }
            public int[] ColliderIndices { get; private set; }
        }
    }
}
