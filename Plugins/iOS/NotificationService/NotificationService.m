#import <UserNotifications/UserNotifications.h>

@interface NotificationService : UNNotificationServiceExtension
@end

@implementation NotificationService {
    void (^_handler)(UNNotificationContent*);
    UNMutableNotificationContent* _content;
}

static NSString* MeheryServiceText(id value) {
    if (![value isKindOfClass:[NSString class]]) {
        return nil;
    }
    NSString* text = [(NSString*)value stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    return text.length == 0 ? nil : text;
}

static NSString* MeheryServiceUrl(id value) {
    NSString* text = MeheryServiceText(value);
    if (text.length == 0 && [value isKindOfClass:[NSDictionary class]]) {
        text = MeheryServiceText(((NSDictionary*)value)[@"image"]) ?: MeheryServiceText(((NSDictionary*)value)[@"imageUrl"]);
    }
    if (text.length == 0) {
        return nil;
    }
    text = [text stringByReplacingOccurrencesOfString:@"\\/" withString:@"/"];
    if (text.length >= 2 && [text hasPrefix:@"\""] && [text hasSuffix:@"\""]) {
        text = [text substringWithRange:NSMakeRange(1, text.length - 2)];
    }
    NSRange https = [text rangeOfString:@"https://" options:NSCaseInsensitiveSearch];
    NSRange http = [text rangeOfString:@"http://" options:NSCaseInsensitiveSearch];
    NSRange range = https.location == NSNotFound ? http : (http.location == NSNotFound || https.location < http.location ? https : http);
    if (range.location == NSNotFound) {
        return nil;
    }
    return [[text substringFromIndex:range.location] stringByTrimmingCharactersInSet:[NSCharacterSet characterSetWithCharactersInString:@"\"'<>] "]];
}

static void MeheryServiceAddText(NSMutableOrderedSet* urls, NSString* text) {
    if (text.length == 0) {
        return;
    }
    text = [text stringByReplacingOccurrencesOfString:@"\\/" withString:@"/"];
    if ([text hasPrefix:@"["]) {
        NSData* raw = [text dataUsingEncoding:NSUTF8StringEncoding];
        id json = raw == nil ? nil : [NSJSONSerialization JSONObjectWithData:raw options:0 error:nil];
        if ([json isKindOfClass:[NSArray class]]) {
            for (id item in (NSArray*)json) {
                NSString* url = MeheryServiceUrl(item);
                if (url != nil) {
                    [urls addObject:url];
                }
            }
            return;
        }
    }
    NSRegularExpression* links = [NSRegularExpression regularExpressionWithPattern:@"https?://[^\\s\\\"'<>\\]\\),]+" options:NSRegularExpressionCaseInsensitive error:nil];
    for (NSTextCheckingResult* match in [links matchesInString:text options:0 range:NSMakeRange(0, text.length)]) {
        [urls addObject:[text substringWithRange:match.range]];
    }
}

static NSArray<NSString*>* MeheryServiceImages(NSDictionary* info) {
    NSMutableOrderedSet* urls = [NSMutableOrderedSet orderedSet];
    NSMutableArray* keys = [@[@"images", @"image_urls", @"imageUrls", @"carousel_images", @"carouselImages", @"imageUrl", @"image_url", @"image", @"imageURL", @"fcm_options"] mutableCopy];
    for (int slot = 1; slot <= 8; slot++) {
        [keys addObject:[NSString stringWithFormat:@"image%d", slot]];
        [keys addObject:[NSString stringWithFormat:@"image_%d", slot]];
    }
    for (NSString* key in keys) {
        id value = info[key];
        if ([value isKindOfClass:[NSArray class]]) {
            for (id item in (NSArray*)value) {
                MeheryServiceAddText(urls, MeheryServiceText(item) ?: @"");
            }
        } else if ([value isKindOfClass:[NSDictionary class]]) {
            NSString* url = MeheryServiceUrl(value);
            if (url != nil) {
                [urls addObject:url];
            }
        } else {
            MeheryServiceAddText(urls, MeheryServiceText(value) ?: @"");
        }
    }
    return urls.array;
}

static NSData* MeheryServiceDownload(NSString* imageUrl) {
    NSURL* link = [NSURL URLWithString:imageUrl];
    if (link == nil) {
        return nil;
    }
    NSMutableURLRequest* request = [NSMutableURLRequest requestWithURL:link cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:15];
    [request setValue:@"Mozilla/5.0" forHTTPHeaderField:@"User-Agent"];
    dispatch_semaphore_t gate = dispatch_semaphore_create(0);
    __block NSData* bytes = nil;
    [[[NSURLSession sharedSession] dataTaskWithRequest:request completionHandler:^(NSData* data, NSURLResponse* response, NSError* error) {
        bytes = data;
        if (bytes.length == 0) {
            NSLog(@"[MeheryPush] service image failed %@", error.localizedDescription ?: @"");
        }
        dispatch_semaphore_signal(gate);
    }] resume];
    dispatch_semaphore_wait(gate, dispatch_time(DISPATCH_TIME_NOW, (int64_t)(15 * NSEC_PER_SEC)));
    return bytes;
}

static void MeheryServiceAttach(UNMutableNotificationContent* content, NSString* imageUrl) {
    NSData* bytes = MeheryServiceDownload(imageUrl);
    if (bytes.length < 8) {
        return;
    }
    const unsigned char* header = (const unsigned char*)bytes.bytes;
    NSString* ext = @"jpg";
    if (header[0] == 0x89 && header[1] == 0x50) {
        ext = @"png";
    } else if (header[0] == 'G' && header[1] == 'I' && header[2] == 'F') {
        ext = @"gif";
    }
    NSString* path = [NSTemporaryDirectory() stringByAppendingPathComponent:[NSString stringWithFormat:@"mehery-service-%@.%@", NSUUID.UUID.UUIDString, ext]];
    if (![bytes writeToFile:path atomically:YES]) {
        return;
    }
    NSError* error = nil;
    UNNotificationAttachment* attachment = [UNNotificationAttachment attachmentWithIdentifier:@"image" URL:[NSURL fileURLWithPath:path] options:nil error:&error];
    if (attachment != nil) {
        content.attachments = @[attachment];
        NSLog(@"[MeheryPush] service image attached");
    } else {
        NSLog(@"[MeheryPush] service attach failed %@", error.localizedDescription ?: @"");
    }
}

static void MeheryServiceAttachAll(UNMutableNotificationContent* content, NSArray<NSString*>* images) {
    NSMutableArray<UNNotificationAttachment*>* attachments = [NSMutableArray array];
    for (NSUInteger index = 0; index < images.count; index++) {
        NSData* bytes = MeheryServiceDownload(images[index]);
        if (bytes.length < 8) {
            continue;
        }
        const unsigned char* header = (const unsigned char*)bytes.bytes;
        NSString* ext = @"jpg";
        if (header[0] == 0x89 && header[1] == 0x50) {
            ext = @"png";
        } else if (header[0] == 'G' && header[1] == 'I' && header[2] == 'F') {
            ext = @"gif";
        }
        NSString* path = [NSTemporaryDirectory() stringByAppendingPathComponent:[NSString stringWithFormat:@"mehery-service-%lu-%@.%@", (unsigned long)index, NSUUID.UUID.UUIDString, ext]];
        if (![bytes writeToFile:path atomically:YES]) {
            continue;
        }
        NSError* error = nil;
        UNNotificationAttachment* attachment = [UNNotificationAttachment attachmentWithIdentifier:[NSString stringWithFormat:@"%lu", (unsigned long)index] URL:[NSURL fileURLWithPath:path] options:nil error:&error];
        if (attachment != nil) {
            [attachments addObject:attachment];
        } else {
            NSLog(@"[MeheryPush] service attach failed %@", error.localizedDescription ?: @"");
        }
    }
    if (attachments.count > 0) {
        content.attachments = attachments;
        NSLog(@"[MeheryPush] service images attached=%lu", (unsigned long)attachments.count);
    }
}

static void MeheryServiceButtons(UNMutableNotificationContent* content, NSDictionary* info, NSUInteger imageCount) {
    NSMutableArray<UNNotificationAction*>* actions = [NSMutableArray array];
    for (int slot = 1; slot <= 3; slot++) {
        NSString* label = MeheryServiceText(info[[NSString stringWithFormat:@"title%d", slot]]);
        if (label == nil) {
            continue;
        }
        [actions addObject:[UNNotificationAction actionWithIdentifier:[NSString stringWithFormat:@"action%d", slot]
                                                                title:label
                                                              options:UNNotificationActionOptionForeground]];
    }
    if (actions.count == 0) {
        NSLog(@"[MeheryPush] service buttons=0");
        return;
    }
    NSString* categoryId = imageCount > 1 ? @"CAROUSEL" : [NSString stringWithFormat:@"mehery.push.%@", NSUUID.UUID.UUIDString];
    UNNotificationCategory* category = [UNNotificationCategory categoryWithIdentifier:categoryId
                                                                              actions:actions
                                                                    intentIdentifiers:@[]
                                                                              options:UNNotificationCategoryOptionNone];
    content.categoryIdentifier = categoryId;
    dispatch_semaphore_t gate = dispatch_semaphore_create(0);
    UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
    [center getNotificationCategoriesWithCompletionHandler:^(NSSet<UNNotificationCategory*>* existing) {
        NSMutableSet* categories = existing ? [existing mutableCopy] : [NSMutableSet set];
        [categories addObject:category];
        [center setNotificationCategories:categories];
        dispatch_semaphore_signal(gate);
    }];
    dispatch_semaphore_wait(gate, dispatch_time(DISPATCH_TIME_NOW, (int64_t)(2 * NSEC_PER_SEC)));
    NSLog(@"[MeheryPush] service buttons=%lu", (unsigned long)actions.count);
}

- (void)didReceiveNotificationRequest:(UNNotificationRequest*)request withContentHandler:(void (^)(UNNotificationContent* _Nonnull))contentHandler {
    _handler = contentHandler;
    _content = [request.content mutableCopy];
    NSDictionary* info = request.content.userInfo;
    NSLog(@"[MeheryPush] service keys=%@", [[info allKeys] componentsJoinedByString:@","]);
    NSArray<NSString*>* images = [info isKindOfClass:[NSDictionary class]] ? MeheryServiceImages(info) : @[];
    NSLog(@"[MeheryPush] service images=%lu", (unsigned long)images.count);
    if (images.count > 0) {
        NSMutableDictionary* stored = [info mutableCopy];
        stored[@"mehery_images"] = images;
        stored[@"mehery_index"] = @0;
        _content.userInfo = stored;
        if (images.count > 1) {
            _content.categoryIdentifier = @"CAROUSEL";
        }
        MeheryServiceAttachAll(_content, images);
    }
    if ([info isKindOfClass:[NSDictionary class]]) {
        MeheryServiceButtons(_content, info, images.count);
    }
    contentHandler(_content);
    _handler = nil;
}

- (void)serviceExtensionTimeWillExpire {
    if (_handler != nil && _content != nil) {
        _handler(_content);
        _handler = nil;
    }
}

@end
