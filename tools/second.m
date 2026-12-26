// Only for the build machine: a second screen without a camera, for as long as this runs. It uses classes that macOS keeps to itself.
// clang -fobjc-arc -framework Cocoa tools/second.m -o build/second
#import <Cocoa/Cocoa.h>
@interface CGVirtualDisplayMode : NSObject
- (instancetype)initWithWidth:(unsigned)w height:(unsigned)h refreshRate:(double)r;
@end
@interface CGVirtualDisplaySettings : NSObject
@property unsigned hiDPI; @property (retain) NSArray *modes;
@end
@interface CGVirtualDisplayDescriptor : NSObject
@property (retain) dispatch_queue_t queue; @property (retain) NSString *name;
@property unsigned maxPixelsWide, maxPixelsHigh, productID, vendorID, serialNum; @property CGSize sizeInMillimeters;
@end
@interface CGVirtualDisplay : NSObject
@property (readonly) unsigned displayID;
- (instancetype)initWithDescriptor:(CGVirtualDisplayDescriptor *)d;
- (BOOL)applySettings:(CGVirtualDisplaySettings *)s;
@end
int main(int argc, char **argv) { @autoreleasepool {
    CGVirtualDisplayDescriptor *d = [NSClassFromString(@"CGVirtualDisplayDescriptor") new];
    d.queue = dispatch_get_main_queue(); d.name = @"Second"; BOOL fine = getenv("FINE") != NULL; unsigned high = fine ? 1000 : 900; d.maxPixelsWide = fine ? 3200 : 1600; d.maxPixelsHigh = fine ? 2000 : 900; d.sizeInMillimeters = CGSizeMake(530, 300); d.productID = 0x1234; d.vendorID = 0x3456; d.serialNum = 1;
    CGVirtualDisplay *v = [[NSClassFromString(@"CGVirtualDisplay") alloc] initWithDescriptor:d];
    CGVirtualDisplaySettings *s = [NSClassFromString(@"CGVirtualDisplaySettings") new];
    s.hiDPI = fine; s.modes = @[[[NSClassFromString(@"CGVirtualDisplayMode") alloc] initWithWidth:1600 height:high refreshRate:60]];
    BOOL ok = [v applySettings:s];
    printf("second screen: %d, id %u\n", ok, v.displayID); fflush(stdout);
    [[NSRunLoop mainRunLoop] runUntilDate:[NSDate dateWithTimeIntervalSinceNow:argc > 1 ? atof(argv[1]) : 60]];
    return ok && v.displayID ? 0 : 1;
} }
