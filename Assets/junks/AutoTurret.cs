using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RotateObject : MonoBehaviour
{
    public float speed = 10.0f;
    private bool rotateClockwise = true;
    private Vector3 startRotation;

    private void Start()
    {
        startRotation = transform.rotation.eulerAngles;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.E))
        {
            if (rotateClockwise)
            {
                StartCoroutine(Rotate(Quaternion.Euler(0, speed * Time.deltaTime, 0)));
            }
            else
            {
                StartCoroutine(Rotate(Quaternion.Euler(0, -speed * Time.deltaTime, 0)));
            }
            rotateClockwise = !rotateClockwise;
        }
    }

    IEnumerator Rotate(Quaternion target)
    {
        float t = 0;
        while (t < 1)
        {
            t += Time.deltaTime / speed;
            transform.rotation = Quaternion.Slerp(transform.rotation, target, t);
            yield return null;
        }
    }
}
