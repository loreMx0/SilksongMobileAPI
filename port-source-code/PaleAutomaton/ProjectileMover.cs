using HutongGames.PlayMaker;
using Silksong.FsmUtil;
using UnityEngine;

namespace PaleAutomaton;

[RequireComponent(typeof(PlayMakerFSM))]
public class ProjectileMover : MonoBehaviour
{
    private static readonly System.Collections.Generic.List<ProjectileMover> ActiveProjectiles = new();
    private Vector3 moveDirection;
    private int speedSet;
    private Rigidbody2D? _rb;
    private DamageHero? _dh;
    private Collider2D? _col;
    private float _suppressDamageUntilTime;

    public void SuppressDamageAfterParry(float seconds)
    {
        var until = Time.time + seconds;
        if (until > _suppressDamageUntilTime)
            _suppressDamageUntilTime = until;
        _dh ??= GetComponent<DamageHero>();
        if (_dh != null) _dh.enabled = false;
    }

    public static void SuppressNearbyProjectilesOnParry(float radius, float seconds)
    {
        if (HeroController.instance == null) return;
        var hPos = HeroController.instance.transform.position;
        var rSq = radius * radius;
        for (var i = ActiveProjectiles.Count - 1; i >= 0; i--)
        {
            var pm = ActiveProjectiles[i];
            if (pm == null || !pm.gameObject.activeInHierarchy) continue;
            var diff = pm.transform.position - hPos;
            if (diff.x * diff.x + diff.y * diff.y <= rSq)
            {
                pm.SuppressDamageAfterParry(seconds);
            }
        }
    }

    private void OnDisable()
    {
        ActiveProjectiles.Remove(this);
        _suppressDamageUntilTime = 0f;
    }

    private void OnEnable()
    {
        _suppressDamageUntilTime = 0f;
        if (!ActiveProjectiles.Contains(this))
            ActiveProjectiles.Add(this);
        if (PaleAutomatonPlugin.songKnight == null || HeroController.instance == null) return;

        var fsm = GetComponent<PlayMakerFSM>();
        if (fsm != null)
        {
            try { fsm.Preprocess(); } catch { }
        }

        _rb ??= GetComponent<Rigidbody2D>();
        if (_rb != null) _rb.velocity = Vector2.zero;

        transform.position = PaleAutomatonPlugin.songKnight.transform.position;
        if (!CustomBehaviour.inPhase4Transition)
        {
            speedSet = 100;
            transform.localScale = new Vector3(2.7f, 2.7f, 1);
            transform.SetRotation2D(0);
            var targetPos = HeroController.instance.transform.position;
            if (PaleAutomatonPlugin.windslashGround)
            {
                moveDirection = transform.position.x < targetPos.x ? Vector3.right : Vector3.left;
                transform.localScale = transform.localScale with { x = transform.localScale.x * (moveDirection.x * -1) };
                transform.position = transform.position with { y = transform.position.y + 2.75f };
            }
            else
            {
                moveDirection = (targetPos - transform.position).normalized;
                var speed = moveDirection.magnitude;
                moveDirection.y = Mathf.Clamp(moveDirection.y, -0.75f * speed, 0.75f * speed);
                var newXSquared = speed * speed - moveDirection.y * moveDirection.y;
                moveDirection.x = Mathf.Sqrt(Mathf.Max(0, newXSquared)) * Mathf.Sign(moveDirection.x);
                var angle = Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg;
                transform.rotation = moveDirection.x < 0 ? Quaternion.Euler(0, 0, angle - 180) : Quaternion.Euler(0, 0, angle + 180);
            }
        }
        else
        {
            speedSet = 75;
            transform.position = transform.position with { y = transform.position.y + 6 };
            transform.localScale = new Vector3(10, 20, 1);
            transform.SetRotation2D(90);
            moveDirection = Vector3.down;
        }
    }

    private void Update()
    {
        if (!CustomBehaviour.inPhase4Transition)
        {
            _dh ??= GetComponent<DamageHero>();
            if (_dh != null)
            {
                var shouldEnableDh = Time.time >= _suppressDamageUntilTime && !Patches.HasActiveParryIframes();
                if (_dh.enabled != shouldEnableDh) _dh.enabled = shouldEnableDh;
            }
            _col ??= GetComponent<Collider2D>();
            if (_col != null && !_col.enabled) _col.enabled = true;
        }

        if (_rb != null) _rb.velocity = Vector2.zero;
        transform.position += moveDirection * (Time.deltaTime * speedSet);
    }
}
