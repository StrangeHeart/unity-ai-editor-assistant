using System.Collections.Generic;
using UnityEngine;

namespace UnityAiAssistant.Test
{
    /// <summary>
    /// 第 4 周代码审查评测用脚本（W4-01 / W4-04）。
    /// 故意埋了 4 个问题（每处用「雷 N」注释标出）；发给模型审查时先去掉这些标记注释。
    /// </summary>
    public class BadExample : MonoBehaviour
    {
        public float moveSpeed = 5f; // 雷 4：命名 / 可见性不规范（public 字段 + camelCase，应为 [SerializeField] private float _moveSpeed）

        [SerializeField] private Transform _target;

        private void Update()
        {
            // 雷 3：_target 未判空（Inspector 里可能没赋值），直接访问 position 会抛 NullReferenceException
            Vector3 targetPosition = _target.position;

            // 雷 1：每帧 new List，产生堆分配（每帧 GC）
            List<Vector3> waypoints = new List<Vector3>();
            waypoints.Add(targetPosition);

            // 雷 2：每帧 GetComponent，未缓存 Rigidbody 引用
            Rigidbody body = GetComponent<Rigidbody>();
            if (body != null)
            {
                body.MovePosition(Vector3.MoveTowards(body.position, waypoints[0], moveSpeed * Time.deltaTime));
            }
        }
    }
}
