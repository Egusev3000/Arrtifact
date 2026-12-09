using UnityEngine;

public static class PlayerRagdollBuilder
{
    public static void EnsureRagdoll(Animator anim)
    {
        if (anim == null || !anim.isHuman || anim.GetComponentsInChildren<CharacterJoint>(true).Length > 0)
            return;

        Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
        if (hips == null) return;

        Rigidbody hipsRb = AddBone(hips, 14f, 0.14f, 0.25f, 1);

        AddLimb(anim, HumanBodyBones.Chest, hipsRb, 12f, 0.14f, 0.32f, 1);
        AddLimb(anim, HumanBodyBones.Head, hipsRb, 5f, 0.11f, 0.22f, 1);

        Rigidbody lArm = AddLimb(anim, HumanBodyBones.LeftUpperArm, hipsRb, 3.5f, 0.06f, 0.26f, 0);
        AddLimb(anim, HumanBodyBones.LeftLowerArm, lArm ?? hipsRb, 2.5f, 0.05f, 0.24f, 0);

        Rigidbody rArm = AddLimb(anim, HumanBodyBones.RightUpperArm, hipsRb, 3.5f, 0.06f, 0.26f, 0);
        AddLimb(anim, HumanBodyBones.RightLowerArm, rArm ?? hipsRb, 2.5f, 0.05f, 0.24f, 0);

        Rigidbody lLeg = AddLimb(anim, HumanBodyBones.LeftUpperLeg, hipsRb, 6f, 0.08f, 0.38f, 1);
        AddLimb(anim, HumanBodyBones.LeftLowerLeg, lLeg ?? hipsRb, 4.5f, 0.065f, 0.38f, 1);

        Rigidbody rLeg = AddLimb(anim, HumanBodyBones.RightUpperLeg, hipsRb, 6f, 0.08f, 0.38f, 1);
        AddLimb(anim, HumanBodyBones.RightLowerLeg, rLeg ?? hipsRb, 4.5f, 0.065f, 0.38f, 1);
    }

    private static Rigidbody AddLimb(Animator anim, HumanBodyBones bone, Rigidbody parentRb, float mass, float radius, float height, int dir)
    {
        Transform t = anim.GetBoneTransform(bone);
        if (t == null) return null;

        Rigidbody body = AddBone(t, mass, radius, height, dir);
        if (parentRb != null && t.GetComponent<CharacterJoint>() == null)
        {
            CharacterJoint joint = t.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parentRb;
            joint.enableProjection = true;
            joint.swingLimitSpring = new SoftJointLimitSpring { spring = 15f, damper = 3f };
            joint.twistLimitSpring = new SoftJointLimitSpring { spring = 15f, damper = 3f };
        }
        return body;
    }

    private static Rigidbody AddBone(Transform t, float mass, float radius, float height, int dir)
    {
        if (!t.TryGetComponent(out Rigidbody body)) body = t.gameObject.AddComponent<Rigidbody>();
        body.mass = mass;
        body.linearDamping = 0.5f;
        body.angularDamping = 2f;

        if (!t.TryGetComponent(out CapsuleCollider col))
        {
            col = t.gameObject.AddComponent<CapsuleCollider>();
            col.radius = radius;
            col.height = height;
            col.direction = dir;
        }
        return body;
    }
}
