using UnityEngine;
using System.Collections.Generic;

namespace MeltTheDeep.Water
{
    public class WaterBall : MonoBehaviour
    {
        private Rigidbody rb;
        public int Level {get; private set;}
        public void Init(int Level)
        {
            this.Level = Level;
            rb = GetComponent<Rigidbody>();
        }
        public void ResetMotion( )
        {
            //set the rigidbody linear and angular velocity to zero
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        public void Start()
        {
            ResetMotion();
        }
    }    
}
