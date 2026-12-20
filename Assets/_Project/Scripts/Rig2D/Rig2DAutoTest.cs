using System.Collections;
using UnityEngine;

namespace Luo2.Rig2D
{
    /// Headless smoke test: run player with -luo2d-test.
    /// Moves, attacks, unlocks + swaps weapon, screenshots, quits.
    public class Rig2DAutoTest : MonoBehaviour
    {
        IEnumerator Start()
        {
            if (!string.Join(" ", System.Environment.GetCommandLineArgs()).Contains("luo2d-test"))
                yield break;
            yield return new WaitForSeconds(0.5f);
            var hero = FindFirstObjectByType<Hero2DController>();
            Debug.Log("[Rig2D] autotest hero=" + (hero ? hero.name : "null"));
            var rb = hero.GetComponent<Rigidbody2D>();
            for (float t = 0; t < 1.2f; t += Time.deltaTime)
            {
                rb.linearVelocity = new Vector2(4f, rb.linearVelocity.y);
                hero.animator.SetBool("IsRunning", true);
                yield return null;
            }
            hero.animator.SetBool("IsRunning", false);
            hero.Attack();
            yield return new WaitForSeconds(0.5f);
            bool unlocked = hero.weaponSocket.Unlock("pipe");
            Debug.Log($"[Rig2D] autotest unlock pipe={unlocked} current={hero.weaponSocket.Current.displayName}");
            hero.weaponSocket.SwapNext();
            Debug.Log($"[Rig2D] autotest swap -> {hero.weaponSocket.Current.displayName}");
            hero.Attack();
            yield return new WaitForSeconds(0.3f);
            ScreenCapture.CaptureScreenshot(Application.persistentDataPath + "/rig2d_play.png");
            yield return new WaitForSeconds(0.5f);
            Debug.Log("[Rig2D] AUTOTEST DONE heroPos=" + hero.transform.position);
            Application.Quit(0);
        }
    }
}
