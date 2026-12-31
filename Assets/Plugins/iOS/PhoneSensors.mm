#import <Foundation/Foundation.h>
#import <CoreMotion/CoreMotion.h>
#import <ARKit/ARKit.h>
#import <simd/simd.h>
#import <QuartzCore/QuartzCore.h>
#import <QuartzCore/CAMetalLayer.h>
#import <UIKit/UIKit.h>
#import "UnityAppController.h"
#import "UnityAppController+Rendering.h"

// Also restarts the timer that tells Unity when to draw, because iOS sometimes leaves it stuck at 30 a second.
//
// Reads two things from the iPhone and hands them to Unity:
// - The motion sensor, 100 times a second: which way the phone faces. Very fast.
// - ARKit, 60 times a second: where the phone is in the real room. It uses the back camera.
//   ARKit is switched OFF for now, because the Xbox controller does the walking. HeadsetStart(1) turns it on.
// Camera pictures are never saved or sent. ARKit only uses them on the phone to work out where it is.

struct Turn { double time; double q[4]; double spin[3]; double gravity[3]; };

static NSLock *gate;
static CMMotionManager *motion;
static NSOperationQueue *motionQueue;
static ARSession *session;
static id<ARSessionDelegate> listener;

static const int Keep = 64;
static Turn turns[Keep];          // the last 0.6 seconds of turns, newest at turnCount - 1
static long turnCount = 0;
static double arTime = 0;
static double arPlace[3], arTurn[4] = {0, 0, 0, 1};
static int arState = 0;           // 0 = not working, 1 = weak, 2 = good
static int arReason = 0;          // why it's weak: 1 starting, 2 moving too fast, 3 not enough to see, 4 finding its place again

static void TrackingState(ARCamera *camera)
{
    ARTrackingState s = camera.trackingState;
    arState = s == ARTrackingStateNormal ? 2 : s == ARTrackingStateLimited ? 1 : 0;
    arReason = 0;
    if (s == ARTrackingStateLimited)
    {
        ARTrackingStateReason r = camera.trackingStateReason;
        arReason = r == ARTrackingStateReasonInitializing ? 1 : r == ARTrackingStateReasonExcessiveMotion ? 2
                 : r == ARTrackingStateReasonInsufficientFeatures ? 3 : 4;
    }
}

// Counts how often iOS offers this app a chance to draw, separately from Unity.
@interface ScreenCounter : NSObject
{ @public long count; double since; double rate; }
- (void)tick:(CADisplayLink *)link;
@end
@implementation ScreenCounter
- (void)tick:(CADisplayLink *)link
{
    count++;
    if (since == 0) { since = link.timestamp; count = 0; }
    else if (link.timestamp - since >= 1) { rate = count / (link.timestamp - since); count = 0; since = link.timestamp; }
}
@end
static ScreenCounter *counter;
static CADisplayLink *counterLink;
static ScreenCounter *quietCounter;      // the same, but on its own thread, so a busy app can't slow it down

@interface PhoneSensorsListener : NSObject <ARSessionDelegate>
@end

@implementation PhoneSensorsListener
- (void)session:(ARSession *)s didUpdateFrame:(ARFrame *)frame
{
    simd_float4x4 m = frame.camera.transform;
    simd_quatf q = simd_quaternion(m);
    [gate lock];
    arTime = frame.timestamp;
    for (int i = 0; i < 3; i++) arPlace[i] = m.columns[3][i];
    for (int i = 0; i < 4; i++) arTurn[i] = q.vector[i];
    TrackingState(frame.camera);
    [gate unlock];
}
- (void)session:(ARSession *)s didFailWithError:(NSError *)error
{
    NSLog(@"Headset: ARKit stopped. %@", error.localizedDescription);
    [gate lock]; arState = 0; [gate unlock];
}
@end

// Makes a new drawing timer and asks for 60 a second. way 1 = Unity's own way, 2 = the older way of asking.
extern "C" void HeadsetNewTimer(int way)
{
    // Not right now, because we're being called from inside the old timer.
    dispatch_async(dispatch_get_main_queue(), ^{
        UnityAppController *app = GetAppController();
        if (app == nil || app.unityUsesMetalDisplayLink) return;
        [app destroyDisplayLink];
        [app createDisplayLink];
        if (way == 2) app.unityDisplayLink.preferredFramesPerSecond = 60;
    });
}

// CHANGED: new. Lets the app draw on 3 pictures in turn instead of 2, so it never waits for the screen to let one go.
extern "C" void HeadsetThreePictures()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        UIView *screen = (UIView *)GetAppController().unityView;
        CALayer *layer = screen.layer;
        if ([layer isKindOfClass:[CAMetalLayer class]]) ((CAMetalLayer *)layer).maximumDrawableCount = 3;
    });
}

// useCamera = 1 also tracks real steps with ARKit.
extern "C" void HeadsetStart(int useCamera)
{
    if (counter == nil)
    {
        counter = [[ScreenCounter alloc] init];
        counterLink = [CADisplayLink displayLinkWithTarget:counter selector:@selector(tick:)];
        [counterLink addToRunLoop:[NSRunLoop mainRunLoop] forMode:NSRunLoopCommonModes];
        quietCounter = [[ScreenCounter alloc] init];
        [NSThread detachNewThreadWithBlock:^{
            CADisplayLink *link = [CADisplayLink displayLinkWithTarget:quietCounter selector:@selector(tick:)];
            [link addToRunLoop:[NSRunLoop currentRunLoop] forMode:NSDefaultRunLoopMode];
            [[NSRunLoop currentRunLoop] run];
        }];
    }
    if (gate == nil) gate = [[NSLock alloc] init];

    if (motion == nil)
    {
        motion = [[CMMotionManager alloc] init];
        motionQueue = [[NSOperationQueue alloc] init];
        motionQueue.maxConcurrentOperationCount = 1;
        motionQueue.qualityOfService = NSQualityOfServiceUserInteractive;
    }
    motion.deviceMotionUpdateInterval = 1.0 / 100.0;
    if (motion.deviceMotionAvailable && !motion.deviceMotionActive)
        [motion startDeviceMotionUpdatesUsingReferenceFrame:CMAttitudeReferenceFrameXArbitraryZVertical toQueue:motionQueue
            withHandler:^(CMDeviceMotion *d, NSError *error)
            {
                if (d == nil) return;
                CMQuaternion q = d.attitude.quaternion;
                CMRotationRate w = d.rotationRate;
                CMAcceleration g = d.gravity;
                [gate lock];
                Turn &t = turns[turnCount % Keep];
                t.time = d.timestamp;
                t.q[0] = q.x; t.q[1] = q.y; t.q[2] = q.z; t.q[3] = q.w;
                t.spin[0] = w.x; t.spin[1] = w.y; t.spin[2] = w.z;
                t.gravity[0] = g.x; t.gravity[1] = g.y; t.gravity[2] = g.z;
                turnCount++;
                [gate unlock];
            }];

    if (!useCamera || ![ARWorldTrackingConfiguration isSupported]) return;
    if (session == nil)
    {
        session = [[ARSession alloc] init];
        listener = [[PhoneSensorsListener alloc] init];
        session.delegate = listener;
        session.delegateQueue = dispatch_queue_create("headset.arkit", DISPATCH_QUEUE_SERIAL);
    }
    ARWorldTrackingConfiguration *config = [[ARWorldTrackingConfiguration alloc] init];
    config.worldAlignment = ARWorldAlignmentGravity;
    config.lightEstimationEnabled = NO;
    // The smallest 60-a-second camera picture is plenty for tracking, and keeps the phone cooler.
    ARVideoFormat *best = nil;
    for (ARVideoFormat *f in ARWorldTrackingConfiguration.supportedVideoFormats)
        if (f.framesPerSecond >= 60 && (best == nil || f.imageResolution.width < best.imageResolution.width)) best = f;
    if (best != nil) config.videoFormat = best;
    [session runWithConfiguration:config];
}

extern "C" void HeadsetStop()
{
    [motion stopDeviceMotionUpdates];
    [session pause];
}

// Fills 32 numbers. The order must match PhoneTracking.cs.
extern "C" void HeadsetRead(double *o)
{
    for (int i = 0; i < 32; i++) o[i] = 0;
    if (gate == nil) return;
    double now = [NSProcessInfo processInfo].systemUptime;
    o[24] = (double)[NSProcessInfo processInfo].thermalState;
    o[31] = quietCounter != nil ? quietCounter->rate : 0; // CHANGED: new
    o[30] = counter != nil ? counter->rate : 0; // CHANGED: new
    o[29] = [NSProcessInfo processInfo].lowPowerModeEnabled ? 1 : 0; // CHANGED: new. Low Power Mode slows apps down
    [gate lock];
    if (turnCount > 0)
    {
        Turn &t = turns[(turnCount - 1) % Keep];
        o[0] = 1;
        o[1] = now - t.time;
        for (int i = 0; i < 4; i++) o[2 + i] = t.q[i];
        for (int i = 0; i < 3; i++) o[6 + i] = t.spin[i];
        for (int i = 0; i < 3; i++) o[9 + i] = t.gravity[i];
    }
    if (arTime > 0)
    {
        o[12] = arState;
        o[13] = arReason;
        o[14] = arTime;
        o[15] = now - arTime;
        for (int i = 0; i < 3; i++) o[16 + i] = arPlace[i];
        for (int i = 0; i < 4; i++) o[19 + i] = arTurn[i];
        // Which way the motion sensor said the phone faced at the moment of that camera picture.
        long oldest = turnCount > Keep ? turnCount - Keep : 0;
        for (long k = turnCount - 1; k > oldest; k--)
        {
            Turn &b = turns[k % Keep], &a = turns[(k - 1) % Keep];
            if (a.time <= arTime && arTime <= b.time)
            {
                double f = b.time > a.time ? (arTime - a.time) / (b.time - a.time) : 0;
                double dot = 0, size = 0;
                for (int i = 0; i < 4; i++) dot += a.q[i] * b.q[i];
                for (int i = 0; i < 4; i++) { o[25 + i] = a.q[i] * (1 - f) + b.q[i] * f * (dot < 0 ? -1 : 1); size += o[25 + i] * o[25 + i]; }
                size = sqrt(size);
                for (int i = 0; i < 4; i++) o[25 + i] /= size;
                o[23] = 1;
                break;
            }
        }
    }
    [gate unlock];
}
