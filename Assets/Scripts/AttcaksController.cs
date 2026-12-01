using UnityEngine;

public class AttcaksController : MonoBehaviour
{
    [SerializeField] float moveSpeed = 10f; 
    [SerializeField] float topBound = 5.7f; 
    
    void Start()
    {
        
    }

    void Update()
    {
        this.transform.Translate(Vector3.up * moveSpeed * Time.deltaTime);

        // mermi ekranın üst sınırını geçtiğinde sahneden silinir
        if (transform.position.y > topBound)
        {
            Destroy(gameObject);
        }
    }
}
