using UnityEngine;

namespace Realmz.Data
{
    /// <summary>
    /// Designer-tunable runtime feel, pacing, and camera framing configuration for City of Bywater.
    /// </summary>
    [CreateAssetMenu(fileName = "RealmzFeelConfig", menuName = "Realmz/Feel Config")]
    public sealed class RealmzFeelConfig : ScriptableObject
    {
        [Header("Exploration Movement")]
        public float exploreStepDurationSeconds = 0.085f;
        public float campSemicircleRadius = 1.15f;

        [Header("Combat Pacing")]
        public float speedDelay1x = 0.42f;
        public float speedDelay2x = 0.18f;
        public float combatMoveStep1x = 0.25f;
        public float combatMoveStep2x = 0.125f;
        public float combatAttack1x = 0.38f;
        public float combatAttack2x = 0.19f;
        public float enemyIntentFlashSeconds = 0.30f;

        [Header("Camera Framing & Controls")]
        public float fieldOfView = 34f;
        public float explorePitchDegrees = 48f;
        public float tacticalPitchDegrees = 64f;
        public float pitchBlendDuration = 0.32f;
        public float exploreDistance = 10.5f;
        public float combatDistance = 12.5f;
        public float followSmoothTime = 0.18f;
        public float zoomSmoothSpeed = 9f;
        public float panSmoothSpeed = 12f;
        public float scrollZoomStep = 1.6f;
        public float keyPanSpeed = 4.2f;
        public float mouseDragPanSpeed = 0.016f;

        [Header("Audio & Atmosphere")]
        public float musicCrossfadeSeconds = 1.5f;
        public float atmosphereTransitionSeconds = 1.05f;

        public float GetSpeedDelay(int speedIndex)
        {
            if (speedIndex <= 0)
            {
                return Mathf.Max(0f, speedDelay1x);
            }

            if (speedIndex == 1)
            {
                return Mathf.Max(0f, speedDelay2x);
            }

            return 0f;
        }

        public float GetCombatMoveDuration(int speedIndex)
        {
            if (speedIndex <= 0)
            {
                return Mathf.Max(0f, combatMoveStep1x);
            }

            if (speedIndex == 1)
            {
                return Mathf.Max(0f, combatMoveStep2x);
            }

            return 0f;
        }

        public float GetCombatAttackDuration(int speedIndex)
        {
            if (speedIndex <= 0)
            {
                return Mathf.Max(0f, combatAttack1x);
            }

            if (speedIndex == 1)
            {
                return Mathf.Max(0f, combatAttack2x);
            }

            return 0f;
        }

        public static RealmzFeelConfig CreateRuntimeDefault()
        {
            return CreateInstance<RealmzFeelConfig>();
        }
    }
}
