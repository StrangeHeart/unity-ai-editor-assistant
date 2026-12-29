using System.Collections.Generic;
using UnityEngine;

namespace UnityAiAssistant.Test
{
    public class BadExample : MonoBehaviour
    {
        public float moveSpeed = 5f;

        [SerializeField] private Transform _target;

        private void Update()
        {
            Vector3 targetPosition = _target.position;

            List<Vector3> waypoints = new List<Vector3>();
            waypoints.Add(targetPosition);

            Rigidbody body = GetComponent<Rigidbody>();
            if (body != null)
            {
                body.MovePosition(Vector3.MoveTowards(body.position, waypoints[0], moveSpeed * Time.deltaTime));
            }
        }
    }
}
