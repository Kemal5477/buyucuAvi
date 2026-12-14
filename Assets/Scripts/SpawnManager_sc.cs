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
            int randomBonus=Random.Range(0,3);
            Instantiate(bonusPrefabs[randomBonus],position,Quaternion.identity);
             
        yield return new WaitForSeconds(Random.Range(timeRange.x,timeRange.y));
    }

}
}
