using UnityEngine;

public class EnemyController : MonoBehaviour
{
    public enum MoveAxis { Horizontal, Vertical }

    [SerializeField] MoveAxis moveAxis = MoveAxis.Horizontal;
    [SerializeField] float Speed;

    float direction = -1f;

    void Update()
    {
        Vector3 step = moveAxis == MoveAxis.Horizontal
            ? new Vector3(direction, 0f, 0f)
            : new Vector3(0f, direction, 0f);

        transform.position += step * Speed * Time.deltaTime;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!collision.gameObject.CompareTag("EnemyBound")) return;

        direction *= -1f;

        // Il flip serve solo al movimento orizzontale: su quello verticale girerebbe la sprite di lato
        if (moveAxis == MoveAxis.Horizontal)
            transform.localScale = new Vector3(-transform.localScale.x, transform.localScale.y, transform.localScale.z);
    }
}