#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.TestTools;

// Kept in the predefined Editor assembly so tests can reference the existing
// Assembly-CSharp without reorganizing the game's assemblies.
public class FeedbackTests
{
    private GameObject root;
    private HitstopManager stop;
    private float savedScale;
    private float savedFixed;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        savedScale = Time.timeScale;
        savedFixed = Time.fixedDeltaTime;
        Time.timeScale = 1f;
        root = new GameObject("Feedback test objects");
        stop = root.AddComponent<HitstopManager>();
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (stop != null) stop.Cancel();
        Object.DestroyImmediate(root);
        Time.timeScale = savedScale;
        Time.fixedDeltaTime = savedFixed;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator CriticalHitHoldsForPointFourRealSecondsAndRestoresSlowMotion()
    {
        Time.timeScale = 0.5f;
        double started = Time.realtimeSinceStartupAsDouble;
        stop.ConfirmedHit(HitstopManager.ImpactKind.Critical);
        Assert.AreEqual(0f, Time.timeScale);
        Assert.That(stop.ReleaseAt - started, Is.EqualTo(0.4).Within(0.02));
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.IsTrue(stop.IsActive);
        Assert.AreEqual(0f, Time.timeScale);
        yield return new WaitForSecondsRealtime(0.25f);
        yield return null;
        Assert.IsFalse(stop.IsActive);
        Assert.AreEqual(0.5f, Time.timeScale);
        Assert.AreEqual(savedFixed, Time.fixedDeltaTime);
    }

    [UnityTest]
    public IEnumerator HeavyFlagUsesPointOneFiveSecondsInsteadOfCriticalDuration()
    {
        double started = Time.realtimeSinceStartupAsDouble;
        stop.ConfirmedHit(true);
        Assert.That(stop.ReleaseAt - started, Is.EqualTo(0.15).Within(0.02));
        yield return new WaitForSecondsRealtime(0.2f);
        yield return null;
        Assert.IsFalse(stop.IsActive);
        Assert.AreEqual(1f, Time.timeScale);
    }

    [UnityTest]
    public IEnumerator NormalHitExpiresUsingUnscaledTime()
    {
        double started = Time.realtimeSinceStartupAsDouble;
        stop.ConfirmedHit(false);
        Assert.That(stop.ReleaseAt - started, Is.EqualTo(0.05).Within(0.02));
        Assert.AreEqual(0f, Time.timeScale);
        yield return new WaitForSecondsRealtime(0.1f);
        yield return null;
        Assert.IsFalse(stop.IsActive);
        Assert.AreEqual(1f, Time.timeScale);
    }

    [Test]
    public void OverlapDoesNotAddDurationsAndDisableRestoresTime()
    {
        stop.Request(0.4f);
        double end = stop.ReleaseAt;
        stop.Request(0.05f);
        Assert.AreEqual(end, stop.ReleaseAt);
        stop.Request(0.5f);
        Assert.That(stop.ReleaseAt - Time.realtimeSinceStartupAsDouble, Is.InRange(0.48, 0.51));
        stop.enabled = false;
        Assert.AreEqual(1f, Time.timeScale);
        Assert.IsFalse(stop.IsActive);
    }

    [Test]
    public void ExistingPauseAndExternalSlowMotionRemainOwnedByTheirCaller()
    {
        Time.timeScale = 0f;
        stop.Request(0.4f);
        Assert.IsFalse(stop.IsActive);
        stop.Cancel();
        Assert.AreEqual(0f, Time.timeScale);
        Time.timeScale = 1f;
        stop.Request(0.4f);
        Time.timeScale = 0.25f;
        stop.Cancel();
        Assert.AreEqual(0.25f, Time.timeScale);
        Time.timeScale = 1f;
        stop.Request(0.4f);
        stop.SendMessage("OnApplicationFocus", false);
        Assert.AreEqual(1f, Time.timeScale);
    }

    [UnityTest]
    public IEnumerator ShakeChangesDuringFreezeAndLeavesNoCorrectionAfterExpiry()
    {
        GameObject cameraObject = Child("Test virtual camera");
        var camera = cameraObject.AddComponent<CinemachineCamera>();
        var shake = cameraObject.AddComponent<CameraFeedback>();
        shake.Play(new CameraFeedback.Shake(2f, 20f, 0.15f));
        stop.Request(0.4f);
        yield return new WaitForSecondsRealtime(0.035f);
        var first = CameraState.Default;
        shake.InvokePostPipelineStageCallback(camera, CinemachineCore.Stage.Noise, ref first, 0f);
        yield return new WaitForSecondsRealtime(0.035f);
        var second = CameraState.Default;
        shake.InvokePostPipelineStageCallback(camera, CinemachineCore.Stage.Noise, ref second, 0f);
        Assert.AreEqual(0f, Time.timeScale);
        Assert.That(Quaternion.Angle(first.OrientationCorrection, second.OrientationCorrection), Is.GreaterThan(0.001f));
        Assert.That(Quaternion.Angle(Quaternion.identity, second.OrientationCorrection), Is.LessThanOrEqualTo(2.51f));
        yield return new WaitForSecondsRealtime(0.12f);
        var expired = CameraState.Default;
        shake.InvokePostPipelineStageCallback(camera, CinemachineCore.Stage.Noise, ref expired, 0f);
        Assert.That(Quaternion.Angle(Quaternion.identity, expired.OrientationCorrection), Is.LessThan(0.001f));
    }

    [Test]
    public void ConfirmedDamageEmitsOncePerTargetPerSwingDespiteMultipleColliders()
    {
        GameObject player = Child("Test attacker");
        var combat = player.AddComponent<PlayerCombat>();
        combat.bladeStart = Child("Blade start").transform;
        combat.bladeEnd = Child("Blade end").transform;
        combat.bladeStart.position = new Vector3(1000f, 1000f, 1000f);
        combat.bladeEnd.position = combat.bladeStart.position + Vector3.up;
        var target = Child("Test target");
        target.transform.position = combat.bladeStart.position + Vector3.up * 0.5f;
        var boss = target.AddComponent<BossHealth>();
        target.AddComponent<BoxCollider>();
        target.AddComponent<SphereCollider>();
        Physics.SyncTransforms();
        int detailedEvents = 0;
        typeof(PlayerCombat).GetField("impactThisSwing", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(combat, HitstopManager.ImpactKind.Critical);
        combat.ImpactConfirmed += (hit, kind, direction) =>
        {
            Assert.AreSame(boss, hit);
            Assert.AreEqual(HitstopManager.ImpactKind.Critical, kind);
            Assert.That(direction.magnitude, Is.EqualTo(1f).Within(0.001f));
            detailedEvents++;
        };
        int events = 0;
        combat.HitConfirmed += (hit, heavy) => { Assert.AreSame(boss, hit); events++; };
        combat.OpenHitWindow();
        var check = typeof(PlayerCombat).GetMethod("CheckBladeHits", BindingFlags.NonPublic | BindingFlags.Instance);
        check.Invoke(combat, null);
        check.Invoke(combat, null);
        Assert.AreEqual(1, events);
        Assert.AreEqual(1, detailedEvents);
        Assert.AreEqual(boss.MaxHealth - combat.damage, boss.CurrentHealth);
        Assert.IsFalse(stop.IsActive); // Detection alone doesn't manufacture feedback dependencies.
    }

    [UnityTest]
    public IEnumerator LandingUsesRealControllerContactAndDoesNotRepeatWhileGrounded()
    {
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        bool addedKeyboard = keyboard == null;
        if (addedKeyboard) keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        try
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform);
            floor.transform.position = new Vector3(1000f, -0.5f, 1000f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            var player = Child("Falling controller");
            player.transform.position = new Vector3(1000f, 3f, 1000f);
            var controller = player.AddComponent<CharacterController>();
            controller.height = 2f;
            controller.center = Vector3.up;
            var movement = player.AddComponent<PlayerMovement>();
            // A historical peak must not be reported as this landing's speed.
            typeof(PlayerMovement).GetField("maximumFallSpeed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(movement, 30f);
            var ground = new GameObject("Ground check");
            ground.transform.SetParent(player.transform, false);
            ground.transform.localPosition = Vector3.up * 0.05f;
            movement.groundCheck = ground.transform;
            movement.groundMask = 1;
            movement.cameraTransform = Child("Movement reference").transform;
            int landings = 0;
            float impactSpeed = 0f;
            movement.Landed += speed => { landings++; impactSpeed = speed; };
            Physics.SyncTransforms();
            double timeout = Time.realtimeSinceStartupAsDouble + 3f;
            while (landings == 0 && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
            Assert.AreEqual(1, landings);
            Assert.That(impactSpeed, Is.InRange(2f, 20f));
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(1, landings);
        }
        finally
        {
            if (addedKeyboard) UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
        }
    }

    [UnityTest]
    public IEnumerator RepeatedRequestsMustYieldAResumeWindow()
    {
        stop.Request(0.4f);
        double endLimit = Time.realtimeSinceStartupAsDouble + 0.66f;
        double timeout = Time.realtimeSinceStartupAsDouble + 1.5f;
        while (stop.IsActive && Time.realtimeSinceStartupAsDouble < timeout)
        {
            stop.Request(0.4f);
            Assert.That(stop.ReleaseAt, Is.LessThanOrEqualTo(endLimit));
            yield return null;
        }
        Assert.IsFalse(stop.IsActive);
        Assert.AreEqual(1f, Time.timeScale);
        stop.Request(0.4f); // A request on the release frame cannot immediately refreeze.
        Assert.IsFalse(stop.IsActive);
    }

    [UnityTest]
    public IEnumerator PositionOnlyKickIsDirectionalBoundedAndResetsOnDisable()
    {
        var cameraObject = Child("Directional test camera");
        var camera = cameraObject.AddComponent<CinemachineCamera>();
        var shake = cameraObject.AddComponent<CameraFeedback>();
        var profile = new CameraFeedback.Shake(0f, 15f, 0.2f);
        profile.positionImpulse = Vector3.down * 0.5f;
        profile.directionInfluence = 1f;
        for (int i = 0; i < 20; i++) shake.Play(profile, Vector3.right);
        yield return new WaitForSecondsRealtime(0.025f);
        var state = CameraState.Default;
        shake.InvokePostPipelineStageCallback(camera, CinemachineCore.Stage.Noise, ref state, 0f);
        Assert.That(state.PositionCorrection.y, Is.LessThan(0f));
        Assert.That(state.PositionCorrection.x, Is.GreaterThan(0f));
        Assert.That(state.PositionCorrection.magnitude, Is.LessThanOrEqualTo(0.1201f));
        Assert.That(Quaternion.Angle(state.OrientationCorrection, Quaternion.identity), Is.LessThan(0.001f));
        shake.enabled = false;
        shake.enabled = true;
        var cleared = CameraState.Default;
        shake.InvokePostPipelineStageCallback(camera, CinemachineCore.Stage.Noise, ref cleared, 0f);
        Assert.AreEqual(Vector3.zero, cleared.PositionCorrection);
    }

    [Test]
    public void LandingProfilesSuppressSoftContactsAndDoNotFreezeByDefault()
    {
        var player = Child("Landing bridge");
        player.AddComponent<PlayerMovement>();
        player.AddComponent<PlayerHealth>();
        player.AddComponent<PlayerCombat>();
        var bridge = player.AddComponent<PlayerImpactFeedback>();
        var cameraObject = Child("Landing test camera");
        cameraObject.AddComponent<CinemachineCamera>();
        var shake = cameraObject.AddComponent<CameraFeedback>();
        typeof(PlayerImpactFeedback).GetField("cameraFeedback", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(bridge, shake);
        typeof(PlayerImpactFeedback).GetField("hitstop", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(bridge, stop);
        bridge.TestSoftLanding();
        var slots = (System.Array)typeof(CameraFeedback).GetField("impulses", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shake);
        int ActiveCount()
        {
            int count = 0;
            foreach (object slot in slots)
            {
                var profile = (CameraFeedback.Shake)slot.GetType().GetField("shake").GetValue(slot);
                if (profile.duration > 0f) count++;
            }
            return count;
        }
        Assert.AreEqual(0, ActiveCount());
        bridge.TestNormalLanding();
        Assert.AreEqual(1, ActiveCount());
        bridge.TestHeavyLanding();
        Assert.AreEqual(2, ActiveCount());
        Assert.IsFalse(stop.IsActive);
    }

    private GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(root.transform);
        return child;
    }
}
#endif
