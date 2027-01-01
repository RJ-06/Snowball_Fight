using UnityEngine;

public class Torch : MonoBehaviour
{

    private void OnTriggerEnter(Collider other)
    {
        if(other.gameObject.TryGetComponent<Hypothermia>(out Hypothermia playerHypothermia))
        {
            playerHypothermia.IsProtected = true;   
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject.TryGetComponent<Hypothermia>(out Hypothermia playerHypothermia))
        {
            playerHypothermia.IsProtected = false;
        }
    }
}
