
using UnityEngine;

public class bizController : MonoBehaviour
{
    public float speed = 5f;

    private Rigidbody2D rb;
    private Vector2 movement;

    [SerializeField] Vector2 sinirX=new Vector2(-7.1f,7.4f);
    [SerializeField] Vector2 sinirY=new Vector2(-3.3f,-1.0f);


    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    void Update()
    {
        movement.x = Input.GetAxisRaw("Horizontal");
        movement.y = Input.GetAxisRaw("Vertical");

        movement = movement.normalized;

        ClampPosition();
    }

    void FixedUpdate()
    {
        rb.linearVelocity = movement * speed;
    }
    void  ClampPosition(){
    Vector3 p=this.transform.position;
    p.x=Mathf.Clamp(p.x, sinirX.x,sinirX.y);
    p.y=Mathf.Clamp(p.y, sinirY.x,sinirY.y);
    this.transform.position=p;
   }
}
