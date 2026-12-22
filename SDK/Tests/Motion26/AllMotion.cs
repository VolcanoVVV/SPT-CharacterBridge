using UnityEngine;
public static class AllMotion {
 public static void Run(){
  MotionProbe.Run();
  InteractionTests.Run();
  InteractionTests.Rifles();
  InteractionTests.Props();
  InteractionTests.Wrists();
  CBCompatibilityTests.Run();
  Debug.Log("MOTION ALL PASS");
 }
}