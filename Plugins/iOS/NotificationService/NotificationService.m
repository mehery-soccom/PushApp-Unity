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

// Stable category ids so background/killed pushes can match registered actions.
static NSString* MeheryServiceCategoryId(NSUInteger actionCount, NSUInteger imageCount) {
    if (imageCount > 1) {
        return @"CAROUSEL";
    }
    if (actionCount <= 0) {
        return @"";
    }
    NSUInteger n = actionCount > 3 ? 3 : actionCount;
    return [NSString stringWithFormat:@"mehery.cta.%lu", (unsigned long)n];
}

static void MeheryServiceReplaceCategory(NSMutableSet<UNNotificationCategory*>* categories, UNNotificationCategory* category) {
    NSMutableArray* remove = [NSMutableArray array];
    for (UNNotificationCategory* existing in categories) {
        if ([existing.identifier isEqualToString:category.identifier]) {
            [remove addObject:existing];
        }
    }
    for (UNNotificationCategory* old in remove) {
        [categories removeObject:old];
    }
    [categories addObject:category];
}

// Registers CTA category, then waits so iOS can apply it before the banner is shown.
static void MeheryServiceButtons(UNMutableNotificationContent* content, NSDictionary* info, NSUInteger imageCount, void (^done)(BOOL registered)) {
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
        if (done) {
            done(NO);
        }
        return;
    }
    if (imageCount > 1) {
        // Keep carousel navigation actions when multiple images are present.
        [actions insertObject:[UNNotificationAction actionWithIdentifier:@"mehery.prev" title:@"Previous" options:UNNotificationActionOptionNone] atIndex:0];
        [actions addObject:[UNNotificationAction actionWithIdentifier:@"mehery.next" title:@"Next" options:UNNotificationActionOptionNone]];
    }
    NSUInteger ctaCount = 0;
    for (UNNotificationAction* action in actions) {
        if ([action.identifier hasPrefix:@"action"]) {
            ctaCount += 1;
        }
    }
    NSString* categoryId = MeheryServiceCategoryId(ctaCount, imageCount);
    UNNotificationCategory* category = [UNNotificationCategory categoryWithIdentifier:categoryId
                                                                              actions:actions
                                                                    intentIdentifiers:@[]
                                                                              options:UNNotificationCategoryOptionNone];
    content.categoryIdentifier = categoryId;
    UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
    [center getNotificationCategoriesWithCompletionHandler:^(NSSet<UNNotificationCategory*>* existing) {
        NSMutableSet* categories = existing ? [existing mutableCopy] : [NSMutableSet set];
        MeheryServiceReplaceCategory(categories, category);
        [center setNotificationCategories:categories];
        NSLog(@"[MeheryPush] service buttons=%lu category=%@", (unsigned long)actions.count, categoryId);
        // setNotificationCategories has no completion; brief delay lets the system apply it.
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.6 * NSEC_PER_SEC)),
                       dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
            if (done) {
                done(YES);
            }
        });
    }];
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
    void (^finish)(void) = ^{
        if (_handler == nil) {
            return;
        }
        _handler(_content);
        _handler = nil;
    };
    if ([info isKindOfClass:[NSDictionary class]]) {
        MeheryServiceButtons(_content, info, images.count, ^(BOOL registered) {
            (void)registered;
            finish();
        });
    } else {
        finish();
    }
}

- (void)serviceExtensionTimeWillExpire {
    if (_handler != nil && _content != nil) {
        _handler(_content);
        _handler = nil;
    }
}

@end
