using UnityEngine;
using System.Collections;

public class SpawnManager_sc : MonoBehaviour
{
     [SerializeField] GameObject []bonusPrefabs;
    [SerializeField] Vector2 xSpawnRange=new Vector2(-6.75f,7.21f);
     [SerializeField] Vector2 ySpawnRange=new Vector2(-1.17f,-3.28f);

     [SerializeField] Vector2 timeRange=new Vector2(3.0f,10.0f);
     bool stopSpawning=false;
    void Start()
    {
        StartCoroutine(SpawnBonusRoutine());
        
    }
    void Update()
    {
        
    }
    public void OnPlayerDeath(){
        stopSpawning=true;
    }
     IEnumerator SpawnBonusRoutine(){
      while(stopSpawning==false){
        float randomX=Random.Range(xSpawnRange.x,xSpawnRange.y);
        float randomY=Random.Range(ySpawnRange.x,ySpawnRange.y);

            Vector3 position=new Vector3(randomX,randomY,0);
            int randomBonus=SelectWeightedBonusIndex();
            if(randomBonus >= 0 && bonusPrefabs[randomBonus] != null)
            {
                Instantiate(bonusPrefabs[randomBonus],position,Quaternion.identity);
            }
             
        yield return new WaitForSeconds(Random.Range(timeRange.x,timeRange.y));
    }

}

    // Can orbu ("can") çıkma olasılığı %25 (Kalkan %37.5, Meteor %37.5)
    private int SelectWeightedBonusIndex()
    {
        if (bonusPrefabs == null || bonusPrefabs.Length == 0) return -1;

        const float healWeight = 2f / 3f; // 0.6667 / (0.6667 + 1 + 1) = %25.0
        float totalWeight = 0f;
        for (int i = 0; i < bonusPrefabs.Length; i++)
        {
            if (bonusPrefabs[i] == null) continue;
            totalWeight += bonusPrefabs[i].CompareTag("can") ? healWeight : 1.0f;
        }

        if (totalWeight <= 0f) return Random.Range(0, bonusPrefabs.Length);

        float roll = Random.Range(0f, totalWeight);
        float acc = 0f;
        for (int i = 0; i < bonusPrefabs.Length; i++)
        {
            if (bonusPrefabs[i] == null) continue;
            acc += bonusPrefabs[i].CompareTag("can") ? healWeight : 1.0f;
            if (roll <= acc) return i;
        }

        return bonusPrefabs.Length - 1;
    }
}
