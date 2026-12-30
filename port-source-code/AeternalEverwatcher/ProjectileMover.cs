using UnityEngine;

namespace AeternalEverwatcher;

public class ProjectileMover : MonoBehaviour
{
    private Vector3 moveDirection;
    private Rigidbody2D? _rb;
    private DamageHero? _dh;
    private Collider2D? _col;

    private void OnEnable()
    {
        if (HeroController.instance == null) return;
        _rb ??= GetComponent<Rigidbody2D>();
        if (_rb != null) _rb.velocity = Vector2.zero;
        moveDirection = transform.position.x < HeroController.instance.transform.position.x ? Vector3.right : Vector3.left;
        transform.localScale = new Vector3(moveDirection.x * -1.75f, Random.Range(1.8f, 2.2f), 1f);
        transform.SetLocalRotation2D(Random.Range(-10, 10));
    }

    private void Update()
    {
        _dh ??= GetComponent<DamageHero>();
        if (_dh != null && !_dh.enabled) _dh.enabled = true;
        _col ??= GetComponent<Collider2D>();
        if (_col != null && !_col.enabled) _col.enabled = true;
        if (_rb != null) _rb.velocity = Vector2.zero;
        transform.position += moveDirection * (Time.deltaTime * 100f);
    }
}
