using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations.Rigging;

public class EnemyDefeat : MonoBehaviour
{
    [Header("Animasi")]
    public Animator animator;
    public string defeatTrigger = "Defeat";

    [Header("Dimatikan saat kalah")]
    [Tooltip("EnemyAI, ProceduralWalkCycle, Weapon, MissileLauncher, BoosterAudio, HeatSource, dll.")]
    public MonoBehaviour[] scriptsToDisable;
    [Tooltip("Semua Rig (kaki, aim) supaya tidak menimpa animasi defeat")]
    public Rig[] rigsToDisable;
    public NavMeshAgent agent;
    public AudioSource[] loopingSounds; // booster, dll.

    bool defeated;

    // Sambungkan ke event On Death
    public void Defeat()
    {
        if (defeated) return;
        defeated = true;

        foreach (var script in scriptsToDisable)
        {
            if (script == null) continue;
            script.StopAllCoroutines();
            script.enabled = false;
        }

        if (agent != null && agent.enabled)
        {
            if (agent.isOnNavMesh) agent.isStopped = true;
            agent.enabled = false;
        }

        foreach (var rig in rigsToDisable)
            if (rig != null) rig.weight = 0f;

        foreach (var sound in loopingSounds)
            if (sound != null) sound.Stop();

        if (animator != null) animator.SetTrigger(defeatTrigger);
    }
}