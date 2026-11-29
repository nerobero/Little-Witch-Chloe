using Unity.VisualScripting;
using UnityEngine;

public class BlobShadowController : BaseBlobShadow
{
    // protected override void Start()
    // {
    //     base.Start();
    //}
    
    protected override void OnEnable()
    {
        base.OnEnable();
        _lastShadowPos = new Vector3(float.NaN, 0f, 0f); // force a recalculation after (re)enable
    }

    // Update is called once per frame
    private Vector3 _lastShadowPos = new Vector3(float.NaN, 0f, 0f);

    private void FixedUpdate()
    {
        // ground under a standing character doesn't change, so skip the raycast until it moves
        if ((transform.position - _lastShadowPos).sqrMagnitude < 0.0001f) return;
        _lastShadowPos = transform.position;

        CalculateShadowPosition();
        // if(shadow != null)
        // {    
        //     Vector2 origin = new Vector2(transform.position.x, transform.position.y - offset);
        //     RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, 20f, movementComp.GetGroundMask());

        //     if (hit.collider)
        //     {
        //         shadow.SetActive(true);
        //         shadow.transform.position = new Vector3(origin.x, hit.point.y, shadow.transform.position.z);

        //         Debug.DrawLine(origin, hit.point, Color.red);
        //         Debug.Log($"BlobShadowController: hit={hit.collider}");

        //         // Change the scale of the shadow.
        //         // height from the ground
        //         float distance = hit.distance;
        //         // 0: max height, 1: on the ground
        //         float scaleRatio = Mathf.Clamp01(1 - (distance / maxHeight));
        //         float multiplier = Mathf.Lerp(minScaleMultiplier, 1f, scaleRatio);

        //         shadow.transform.localScale = _baseLocalScale * multiplier;

        //         if(shadowSR != null)
        //         {
        //             Color newColor = shadowSR.color;
        //             newColor.a = scaleRatio * 0.6f;
        //             shadowSR.color = newColor;
        //         }
        //     }
        //     else
        //     {
        //         shadow.SetActive(false);
        //     }
        // }
    }
}
