#import <UIKit/UIKit.h>
#import <WebKit/WebKit.h>
#import <UserNotifications/UserNotifications.h>
#import <FirebaseCore/FirebaseCore.h>
#import <FirebaseMessaging/FirebaseMessaging.h>
#import <objc/runtime.h>
#import <string.h>

extern "C" void UnitySendMessage(const char* objectName, const char* methodName, const char* message);

static void MeheryInstallDelegate(void);

static char s_token[512];
static void (*s_originalDidRegister)(id, SEL, UIApplication*, NSData*);
static void (*s_originalDidReceive)(id, SEL, UIApplication*, NSDictionary*, void (^)(UIBackgroundFetchResult));
static NSString* s_lastPushKey = nil;
static NSTimeInterval s_lastPushAt = 0;

static NSString* MeheryHexToken(NSData* deviceToken) {
    const unsigned char* bytes = (const unsigned char*)deviceToken.bytes;
    NSMutableString* hex = [NSMutableString stringWithCapacity:deviceToken.length * 2];
    for (NSUInteger i = 0; i < deviceToken.length; i++) {
        [hex appendFormat:@"%02x", bytes[i]];
    }
    return hex;
}

static void MeheryDeliverToken(NSString* hex) {
    if (hex.length == 0) {
        return;
    }
    strncpy(s_token, hex.UTF8String, sizeof(s_token) - 1);
    s_token[sizeof(s_token) - 1] = '\0';
    UnitySendMessage("MeheryPush", "OnNativeToken", s_token);
}

static NSString* MeheryPref(NSString* key) {
    id value = [[NSUserDefaults standardUserDefaults] stringForKey:key];
    return [value isKindOfClass:[NSString class]] ? (NSString*)value : @"";
}

static NSString* MeheryFirst(NSDictionary* data, NSArray<NSString*>* keys);

static void MeheryApplyDeviceHeaders(NSMutableURLRequest* request, NSString* deviceId) {
    NSString* bundleId = [NSBundle mainBundle].bundleIdentifier ?: @"";
    CGSize size = [UIScreen mainScreen].bounds.size;
    [request setValue:@"application/json" forHTTPHeaderField:@"Content-Type"];
    [request setValue:@"0.1.21" forHTTPHeaderField:@"X-App-Version"];
    [request setValue:bundleId forHTTPHeaderField:@"X-Bundle-ID"];
    [request setValue:deviceId forHTTPHeaderField:@"X-Device-ID"];
    [request setValue:@"iOS" forHTTPHeaderField:@"X-OS-Name"];
    [request setValue:@"iOS" forHTTPHeaderField:@"X-System-Name"];
    [request setValue:[UIDevice currentDevice].systemVersion forHTTPHeaderField:@"X-OS-Version"];
    [request setValue:[UIDevice currentDevice].model forHTTPHeaderField:@"X-Device-Model"];
    [request setValue:[NSString stringWithFormat:@"%dx%d", (int)size.width, (int)size.height] forHTTPHeaderField:@"X-Screen-Resolution"];
    [request setValue:(size.width > size.height ? @"Landscape" : @"Portrait") forHTTPHeaderField:@"X-Device-Orientation"];
}

static NSString* MeheryJsonEscape(NSString* value) {
    NSString* text = value ?: @"";
    text = [text stringByReplacingOccurrencesOfString:@"\\" withString:@"\\\\"];
    return [text stringByReplacingOccurrencesOfString:@"\"" withString:@"\\\""];
}

static void MeheryAppendJson(NSMutableString* json, NSString* key, NSString* value) {
    if (value.length == 0) {
        return;
    }
    [json appendFormat:@",\"%@\":\"%@\"", key, MeheryJsonEscape(value)];
}

static void MeheryTrackPush(NSDictionary* info, NSString* event, NSString* ctaLabel, NSString* buttonId) {
    if (![info isKindOfClass:[NSDictionary class]] || event.length == 0) {
        return;
    }
    NSString* token = MeheryFirst(info, @[@"t", @"click_token", @"clickToken", @"track_token", @"trackToken"]);
    if (token.length == 0) {
        NSLog(@"[MeheryPush] push track skipped, click token missing");
        return;
    }
    NSString* server = MeheryPref(@"mehery_server_url");
    if (server.length == 0) {
        NSLog(@"[MeheryPush] push track skipped, server url is empty");
        return;
    }
    NSString* userId = MeheryPref(@"mehery_user_id");
    if (userId.length == 0) {
        userId = MeheryPref(@"mehery_guest_id");
    }
    NSString* deviceId = MeheryPref(@"mehery_device_id");
    NSMutableString* json = [NSMutableString stringWithFormat:@"{\"t\":\"%@\",\"event\":\"%@\"", MeheryJsonEscape(token), MeheryJsonEscape(event)];
    MeheryAppendJson(json, @"messageId", MeheryFirst(info, @[@"messageId", @"message_id"]));
    MeheryAppendJson(json, @"filterId", MeheryFirst(info, @[@"filterId", @"filter_id"]));
    MeheryAppendJson(json, @"notificationId", MeheryFirst(info, @[@"notification_id", @"notificationId"]));
    MeheryAppendJson(json, @"user_id", userId);
    MeheryAppendJson(json, @"device_id", deviceId);
    if (userId.length > 0 && deviceId.length > 0) {
        MeheryAppendJson(json, @"contact_id", [NSString stringWithFormat:@"%@_%@", userId, deviceId]);
    }
    MeheryAppendJson(json, @"p_id", MeheryPref(@"mehery_p_id"));
    MeheryAppendJson(json, @"session_id", MeheryPref(@"mehery_session_id"));
    if ([event isEqualToString:@"dismissed"]) {
        [json appendString:@",\"data\":{}"];
    } else if ([event isEqualToString:@"opened"]) {
        if (ctaLabel.length > 0) {
            [json appendFormat:@",\"data\":{\"ctaId\":\"%@\"}", MeheryJsonEscape(ctaLabel)];
        }
    } else if ([event isEqualToString:@"cta"]) {
        [json appendFormat:@",\"data\":{\"ctaId\":\"%@\",\"button_id\":\"%@\"}", MeheryJsonEscape(ctaLabel), MeheryJsonEscape(buttonId)];
    }
    [json appendString:@"}"];
    NSData* body = [json dataUsingEncoding:NSUTF8StringEncoding];
    NSString* url = [server stringByAppendingString:@"/pushapp/api/v1/notification/push/track"];
    NSMutableURLRequest* request = [NSMutableURLRequest requestWithURL:[NSURL URLWithString:url]];
    request.HTTPMethod = @"POST";
    [request setValue:@"application/json" forHTTPHeaderField:@"Content-Type"];
    [request setValue:@"iOS" forHTTPHeaderField:@"X-OS-Name"];
    request.HTTPBody = body;
    [[[NSURLSession sharedSession] dataTaskWithRequest:request completionHandler:^(NSData* data, NSURLResponse* response, NSError* error) {
        NSInteger code = [response isKindOfClass:[NSHTTPURLResponse class]] ? ((NSHTTPURLResponse*)response).statusCode : 0;
        NSLog(@"[MeheryPush] push track %@ %ld %@", event, (long)code, error.localizedDescription ?: @"");
    }] resume];
}

static void MeheryPostJson(NSString* path, NSDictionary* body, NSString* deviceId, NSString* label) {
    NSString* server = MeheryPref(@"mehery_server_url");
    if (server.length == 0) {
        NSLog(@"[MeheryPush] %@ skipped, server missing", label);
        return;
    }
    NSData* json = [NSJSONSerialization dataWithJSONObject:body options:0 error:nil];
    NSString* url = [server stringByAppendingString:path];
    NSMutableURLRequest* request = [NSMutableURLRequest requestWithURL:[NSURL URLWithString:url]];
    request.HTTPMethod = @"POST";
    request.HTTPBody = json;
    MeheryApplyDeviceHeaders(request, deviceId);
    [[[NSURLSession sharedSession] dataTaskWithRequest:request completionHandler:^(NSData* data, NSURLResponse* response, NSError* error) {
        NSInteger code = [response isKindOfClass:[NSHTTPURLResponse class]] ? ((NSHTTPURLResponse*)response).statusCode : 0;
        NSLog(@"[MeheryPush] %@ %ld %@", label, (long)code, error.localizedDescription ?: @"");
    }] resume];
}

static void MeheryUploadFcmToken(NSString* fcmToken, NSString* apnsToken, int attempt) {
    NSString* deviceId = MeheryPref(@"mehery_device_id");
    NSString* userId = MeheryPref(@"mehery_user_id");
    NSString* guestId = MeheryPref(@"mehery_guest_id");
    NSString* identity = userId.length > 0 ? userId : guestId;
    NSString* token = apnsToken.length > 0 ? apnsToken : MeheryPref(@"mehery_device_token");
    NSString* channel = MeheryPref(@"mehery_channel_id");
    if (fcmToken.length == 0 || deviceId.length == 0 || token.length == 0 || channel.length == 0) {
        if (attempt < 8) {
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(2 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                MeheryUploadFcmToken(fcmToken, apnsToken, attempt + 1);
            });
        } else {
            NSLog(@"[MeheryPush] fcm token not sent, registration prefs missing");
        }
        return;
    }
    NSDictionary* registerBody = @{
        @"platform": @"ios",
        @"token": token,
        @"device_id": deviceId,
        @"channel_id": channel,
        @"fcm_token": fcmToken,
    };
    MeheryPostJson(@"/pushapp/api/device/register", registerBody, deviceId, @"device register");
    if (identity.length == 0) {
        if (attempt < 8) {
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(2 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                MeheryUploadFcmToken(fcmToken, apnsToken, attempt + 1);
            });
        }
        return;
    }
    NSDictionary* updateBody = @{
        @"contact_id": [NSString stringWithFormat:@"%@_%@", identity, deviceId],
        @"token": token,
        @"channel_id": channel,
        @"fcm_token": fcmToken,
    };
    MeheryPostJson(@"/pushapp/api/update/token", updateBody, deviceId, @"fcm token update");
}

static BOOL MeheryIsSandboxPush(void) {
    NSString* path = [[NSBundle mainBundle] pathForResource:@"embedded" ofType:@"mobileprovision"];
    NSString* text = path == nil ? nil : [NSString stringWithContentsOfFile:path encoding:NSISOLatin1StringEncoding error:nil];
    if (text.length == 0) {
        return NO;
    }
    NSRange marker = [text rangeOfString:@"<key>aps-environment</key>"];
    if (marker.location == NSNotFound) {
        return NO;
    }
    NSString* tail = [text substringFromIndex:marker.location];
    NSRange end = [tail rangeOfString:@"</string>"];
    NSString* slice = end.location == NSNotFound ? tail : [tail substringToIndex:end.location];
    return [slice containsString:@"development"];
}

static void MeheryFetchFcmToken(NSData* deviceToken, NSString* apns, int attempt) {
    FIRMessaging* messaging = [FIRMessaging messaging];
    [messaging tokenWithCompletion:^(NSString* fcmToken, NSError* error) {
        if (fcmToken.length == 0) {
            NSLog(@"[MeheryPush] fcm token failed %@", error.localizedDescription ?: @"");
            if (attempt < 8) {
                dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(2 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                    MeheryFetchFcmToken(deviceToken, apns, attempt + 1);
                });
            }
            return;
        }
        NSLog(@"[MeheryPush] fcm token ready");
        MeheryInstallDelegate();
        [messaging subscribeToTopic:@"topic_pushapp_all_flutter" completion:^(NSError* topicError) {
            NSLog(@"[MeheryPush] topic %@", topicError == nil ? @"subscribed" : topicError.localizedDescription);
        }];
        MeheryUploadFcmToken(fcmToken, apns, 0);
    }];
}

static void MeheryConnectFirebase(NSData* deviceToken) {
    if (deviceToken.length == 0) {
        return;
    }
    if ([FIRApp defaultApp] == nil) {
        [FIRApp configure];
    }
    BOOL sandbox = MeheryIsSandboxPush();
    NSLog(@"[MeheryPush] apns environment %@", sandbox ? @"sandbox" : @"production");
    NSData* token = [deviceToken copy];
    NSString* apns = MeheryHexToken(token);
    FIRMessaging* messaging = [FIRMessaging messaging];
    messaging.autoInitEnabled = YES;
    [messaging setAPNSToken:token type:sandbox ? FIRMessagingAPNSTokenTypeSandbox : FIRMessagingAPNSTokenTypeProd];
    MeheryFetchFcmToken(token, apns, 0);
}

static void MeheryDidRegister(id self, SEL cmd, UIApplication* application, NSData* deviceToken) {
    if (s_originalDidRegister != NULL) {
        s_originalDidRegister(self, cmd, application, deviceToken);
    }
    MeheryInstallDelegate();
    MeheryDeliverToken(MeheryHexToken(deviceToken));
    MeheryConnectFirebase(deviceToken);
}

static NSString* MeheryText(id value) {
    if (![value isKindOfClass:[NSString class]]) {
        return nil;
    }
    NSString* text = [(NSString*)value stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    return text.length == 0 ? nil : text;
}

static NSString* MeheryFirst(NSDictionary* data, NSArray<NSString*>* keys) {
    for (NSString* key in keys) {
        NSString* text = MeheryText(data[key]);
        if (text != nil) {
            return text;
        }
    }
    return nil;
}

static BOOL MeheryHasAlert(NSDictionary* userInfo) {
    NSDictionary* aps = userInfo[@"aps"];
    if (![aps isKindOfClass:[NSDictionary class]]) {
        return NO;
    }
    id alert = aps[@"alert"];
    if (MeheryText(alert) != nil) {
        return YES;
    }
    if ([alert isKindOfClass:[NSDictionary class]]) {
        // Any non-empty alert dictionary means APNs already presented (or will present) a banner.
        return ((NSDictionary*)alert).count > 0;
    }
    // mutable-content / badge / sound with custom title fields still count as a visible push.
    if (aps[@"mutable-content"] != nil || aps[@"mutable_content"] != nil) {
        return MeheryFirst(userInfo, @[@"title", @"message1", @"body", @"message", @"message2"]) != nil;
    }
    return NO;
}

static NSString* MeheryMessageId(NSDictionary* info) {
    return MeheryFirst(info, @[
        @"gcm.message_id", @"google.message_id", @"messageId", @"message_id",
        @"notification_id", @"notificationId", @"fcm_message_id", @"collapse_key"
    ]);
}

static BOOL MeheryAlreadyHandledPush(NSDictionary* info) {
    NSString* mid = MeheryMessageId(info);
    if (mid.length == 0) {
        return NO;
    }
    NSUserDefaults* defaults = [NSUserDefaults standardUserDefaults];
    NSArray* seen = [defaults arrayForKey:@"mehery_seen_push_ids"];
    if (![seen isKindOfClass:[NSArray class]]) {
        seen = @[];
    }
    if ([seen containsObject:mid]) {
        return YES;
    }
    NSMutableArray* next = [seen mutableCopy];
    [next addObject:mid];
    while (next.count > 40) {
        [next removeObjectAtIndex:0];
    }
    [defaults setObject:next forKey:@"mehery_seen_push_ids"];
    return NO;
}

static BOOL MeheryDuplicate(NSString* title, NSString* body) {
    NSString* key = [NSString stringWithFormat:@"%@\n%@", title ?: @"", body ?: @""];
    NSTimeInterval now = [NSDate date].timeIntervalSince1970;
    if ([key isEqualToString:s_lastPushKey] && now - s_lastPushAt < 8.0) {
        return YES;
    }
    s_lastPushKey = key;
    s_lastPushAt = now;
    return NO;
}

static NSString* MeheryOpenDestination(NSDictionary* data) {
    NSString* value = MeheryFirst(data, @[
        @"notification_url", @"notificationUrl", @"deeplink", @"deep_link", @"deepLink",
        @"click_url", @"clickUrl", @"landing_url", @"landingUrl", @"link", @"url"
    ]);
    if (value.length == 0) {
        return nil;
    }
    if ([value containsString:@"://"] || [value hasPrefix:@"/"] || [value rangeOfString:@"^[A-Za-z0-9_-]+$" options:NSRegularExpressionSearch].location != NSNotFound) {
        return value;
    }
    return nil;
}

static void MeheryOpenDestinationNow(NSString* destination) {
    if (destination.length == 0) {
        return;
    }
    if ([destination containsString:@"://"]) {
        NSURL* link = [NSURL URLWithString:destination];
        if (link != nil) {
            [[UIApplication sharedApplication] openURL:link options:@{} completionHandler:nil];
        }
        return;
    }
    [[NSUserDefaults standardUserDefaults] setObject:destination forKey:@"mehery_pending_open"];
    UnitySendMessage("MeheryPush", "OnNotificationOpen", destination.UTF8String);
}

static NSString* MeheryImageUrl(id value) {
    NSString* text = MeheryText(value);
    if (text.length == 0 && [value isKindOfClass:[NSDictionary class]]) {
        text = MeheryFirst((NSDictionary*)value, @[@"image", @"imageUrl", @"image_url", @"url", @"src"]);
    }
    if (text.length == 0) {
        return nil;
    }
    text = [text stringByReplacingOccurrencesOfString:@"\\/" withString:@"/"];
    if (text.length >= 2 && [text hasPrefix:@"\""] && [text hasSuffix:@"\""]) {
        text = [text substringWithRange:NSMakeRange(1, text.length - 2)];
    }
    NSString* decoded = [text stringByRemovingPercentEncoding];
    if (decoded.length > 0) {
        text = decoded;
    }
    NSRange https = [text rangeOfString:@"https://" options:NSCaseInsensitiveSearch];
    NSRange http = [text rangeOfString:@"http://" options:NSCaseInsensitiveSearch];
    NSRange range = https.location == NSNotFound ? http : (http.location == NSNotFound || https.location < http.location ? https : http);
    if (range.location == NSNotFound) {
        return nil;
    }
    text = [[text substringFromIndex:range.location] stringByTrimmingCharactersInSet:[NSCharacterSet characterSetWithCharactersInString:@"\"'<>] "]];
    return text.length == 0 ? nil : text;
}

static void MeheryCollectImages(NSMutableOrderedSet* urls, id value) {
    if ([value isKindOfClass:[NSArray class]]) {
        for (id item in (NSArray*)value) {
            MeheryCollectImages(urls, item);
        }
        return;
    }
    if ([value isKindOfClass:[NSDictionary class]]) {
        NSString* nested = MeheryImageUrl(value);
        if (nested != nil) {
            [urls addObject:nested];
        }
        return;
    }
    NSString* text = MeheryText(value);
    if (text.length == 0) {
        return;
    }
    text = [text stringByReplacingOccurrencesOfString:@"\\/" withString:@"/"];
    if ([text hasPrefix:@"["]) {
        NSData* raw = [text dataUsingEncoding:NSUTF8StringEncoding];
        id json = raw == nil ? nil : [NSJSONSerialization JSONObjectWithData:raw options:0 error:nil];
        if ([json isKindOfClass:[NSArray class]] || [json isKindOfClass:[NSDictionary class]]) {
            MeheryCollectImages(urls, json);
            return;
        }
    }
    NSRegularExpression* links = [NSRegularExpression regularExpressionWithPattern:@"https?://[^\\s\\\"'<>\\]\\),]+" options:NSRegularExpressionCaseInsensitive error:nil];
    NSArray<NSTextCheckingResult*>* matches = [links matchesInString:text options:0 range:NSMakeRange(0, text.length)];
    for (NSTextCheckingResult* match in matches) {
        [urls addObject:[text substringWithRange:match.range]];
    }
}

static NSArray<NSString*>* MeheryImages(NSDictionary* data) {
    NSMutableOrderedSet* urls = [NSMutableOrderedSet orderedSet];
    NSMutableArray* keys = [@[@"images", @"image_urls", @"imageUrls", @"carousel_images", @"carouselImages", @"imageUrl", @"image_url", @"image", @"imageURL", @"fcm_options"] mutableCopy];
    for (int slot = 1; slot <= 8; slot++) {
        [keys addObject:[NSString stringWithFormat:@"image%d", slot]];
        [keys addObject:[NSString stringWithFormat:@"image_%d", slot]];
    }
    for (NSString* key in keys) {
        MeheryCollectImages(urls, data[key]);
    }
    return urls.array;
}

static void MeheryShow(NSDictionary* userInfo, NSString* title, NSString* body, NSArray<NSString*>* images, NSInteger index) {
    if (images.count > 0) {
        if (index < 0) index = 0;
        if (index >= (NSInteger)images.count) index = images.count - 1;
    }
    NSMutableDictionary* info = userInfo ? [userInfo mutableCopy] : [NSMutableDictionary dictionary];
    if (images.count > 0) {
        info[@"mehery_images"] = images;
        info[@"mehery_index"] = @(index);
    }
    UNMutableNotificationContent* content = [UNMutableNotificationContent new];
    content.title = title;
    content.body = body;
    content.sound = [UNNotificationSound defaultSound];
    info[@"mehery_local"] = @YES;
    content.userInfo = info;
    if (images.count > 1) {
        content.categoryIdentifier = @"CAROUSEL";
    }
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
        NSMutableArray<UNNotificationAttachment*>* attachments = [NSMutableArray array];
        for (NSUInteger imageIndex = 0; imageIndex < images.count; imageIndex++) {
            NSString* imageUrl = images[imageIndex];
            if (imageUrl.length == 0) {
                continue;
            }
            NSLog(@"[MeheryPush] image %@", imageUrl);
            NSURL* imageLink = [NSURL URLWithString:imageUrl];
            if (imageLink == nil) {
                NSString* encoded = [imageUrl stringByAddingPercentEncodingWithAllowedCharacters:[NSCharacterSet URLQueryAllowedCharacterSet]];
                imageLink = encoded == nil ? nil : [NSURL URLWithString:encoded];
            }
            NSData* bytes = nil;
            if (imageLink != nil) {
                NSMutableURLRequest* imageRequest = [NSMutableURLRequest requestWithURL:imageLink cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:12];
                [imageRequest setValue:@"Mozilla/5.0" forHTTPHeaderField:@"User-Agent"];
                dispatch_semaphore_t gate = dispatch_semaphore_create(0);
                __block NSData* downloaded = nil;
                [[[NSURLSession sharedSession] dataTaskWithRequest:imageRequest completionHandler:^(NSData* data, NSURLResponse* response, NSError* error) {
                    downloaded = data;
                    if (downloaded.length == 0) {
                        NSLog(@"[MeheryPush] image download failed %@", error.localizedDescription ?: @"");
                    }
                    dispatch_semaphore_signal(gate);
                }] resume];
                dispatch_semaphore_wait(gate, dispatch_time(DISPATCH_TIME_NOW, (int64_t)(12 * NSEC_PER_SEC)));
                bytes = downloaded;
            }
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
            NSString* path = [NSTemporaryDirectory() stringByAppendingPathComponent:[NSString stringWithFormat:@"mehery-%lu-%@.%@", (unsigned long)imageIndex, NSUUID.UUID.UUIDString, ext]];
            if (![bytes writeToFile:path atomically:YES]) {
                continue;
            }
            NSError* attachmentError = nil;
            UNNotificationAttachment* attachment = [UNNotificationAttachment attachmentWithIdentifier:[NSString stringWithFormat:@"%lu", (unsigned long)imageIndex] URL:[NSURL fileURLWithPath:path] options:nil error:&attachmentError];
            if (attachment != nil) {
                [attachments addObject:attachment];
            } else {
                NSLog(@"[MeheryPush] image attach failed %@", attachmentError.localizedDescription ?: @"");
            }
        }
        if (attachments.count > 0) {
            content.attachments = attachments;
            NSLog(@"[MeheryPush] images attached=%lu", (unsigned long)attachments.count);
        }
        dispatch_async(dispatch_get_main_queue(), ^{
    NSMutableArray<UNNotificationAction*>* actions = [NSMutableArray array];
    for (int slot = 1; slot <= 3; slot++) {
        NSString* label = MeheryText(userInfo[[NSString stringWithFormat:@"title%d", slot]]);
        if (label == nil) {
            continue;
        }
        UNNotificationAction* action = [UNNotificationAction actionWithIdentifier:[NSString stringWithFormat:@"action%d", slot]
                                                                            title:label
                                                                          options:UNNotificationActionOptionForeground];
        [actions addObject:action];
    }
    NSString* messageId = MeheryMessageId(userInfo);
    NSString* identifier = images.count > 1
        ? @"mehery.carousel"
        : (messageId.length > 0 ? [NSString stringWithFormat:@"mehery.%@", messageId] : [NSString stringWithFormat:@"mehery.%@", NSUUID.UUID.UUIDString]);
    if (images.count > 1) {
        content.categoryIdentifier = @"CAROUSEL";
        [actions insertObject:[UNNotificationAction actionWithIdentifier:@"mehery.prev" title:@"Previous" options:UNNotificationActionOptionNone] atIndex:0];
        [actions addObject:[UNNotificationAction actionWithIdentifier:@"mehery.next" title:@"Next" options:UNNotificationActionOptionNone]];
    }
    void (^post)(void) = ^{
        // Same id replaces any prior local copy instead of stacking duplicates.
        UNTimeIntervalNotificationTrigger* trigger = [UNTimeIntervalNotificationTrigger triggerWithTimeInterval:0.1 repeats:NO];
        UNNotificationRequest* request = [UNNotificationRequest requestWithIdentifier:identifier content:content trigger:trigger];
        [[UNUserNotificationCenter currentNotificationCenter] addNotificationRequest:request withCompletionHandler:^(NSError* error) {
            if (error != nil) {
                NSLog(@"[MeheryPush] show push failed %@", error);
            }
        }];
    };
    if (actions.count > 0) {
        NSUInteger ctaCount = 0;
        for (UNNotificationAction* action in actions) {
            if ([action.identifier hasPrefix:@"action"]) {
                ctaCount += 1;
            }
        }
        // Stable ids (not UUID) so Notification Center can resolve actions when backgrounded/killed.
        NSString* categoryId = images.count > 1 ? @"CAROUSEL" : [NSString stringWithFormat:@"mehery.cta.%lu", (unsigned long)ctaCount];
        UNNotificationCategory* category = [UNNotificationCategory categoryWithIdentifier:categoryId
                                                                                  actions:actions
                                                                        intentIdentifiers:@[]
                                                                                  options:UNNotificationCategoryOptionNone];
        content.categoryIdentifier = categoryId;
        UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
        [center getNotificationCategoriesWithCompletionHandler:^(NSSet<UNNotificationCategory*>* existing) {
            NSMutableSet* categories = existing ? [existing mutableCopy] : [NSMutableSet set];
            NSMutableArray* remove = [NSMutableArray array];
            for (UNNotificationCategory* old in categories) {
                if ([old.identifier isEqualToString:categoryId]) {
                    [remove addObject:old];
                }
            }
            for (UNNotificationCategory* old in remove) {
                [categories removeObject:old];
            }
            [categories addObject:category];
            [center setNotificationCategories:categories];
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.35 * NSEC_PER_SEC)), dispatch_get_main_queue(), post);
        }];
    } else {
        post();
    }
    NSLog(@"[MeheryPush] showing push title=%@ buttons=%lu image=%@ category=%@", title, (unsigned long)actions.count, content.attachments.count > 0 ? @"yes" : @"no", content.categoryIdentifier ?: @"");
        });
    });
}

static void MeheryHandleRemote(NSDictionary* userInfo) {
    if (![userInfo isKindOfClass:[NSDictionary class]]) {
        return;
    }
    if ([userInfo[@"mehery_local"] boolValue]) {
        return;
    }
    NSLog(@"[MeheryPush] remote keys=%@", [[userInfo allKeys] componentsJoinedByString:@","]);
    if (MeheryAlreadyHandledPush(userInfo)) {
        NSLog(@"[MeheryPush] skipped already-handled messageId=%@", MeheryMessageId(userInfo));
        return;
    }
    NSArray<NSString*>* images = MeheryImages(userInfo);
    BOOL hasButton = MeheryText(userInfo[@"title1"]) != nil || MeheryText(userInfo[@"title2"]) != nil || MeheryText(userInfo[@"title3"]) != nil;
    NSLog(@"[MeheryPush] image count=%lu buttons=%@", (unsigned long)images.count, hasButton ? @"yes" : @"no");
    if (MeheryHasAlert(userInfo) && images.count == 0 && !hasButton) {
        return;
    }
    NSString* title = MeheryFirst(userInfo, @[@"title", @"message1"]);
    NSString* body = MeheryFirst(userInfo, @[@"body", @"message", @"message2"]);
    if (title == nil && body == nil && images.count == 0) {
        return;
    }
    if (title == nil) {
        title = @"Notification";
    }
    if (body == nil) {
        body = @"You have a new message";
    }
    if (MeheryDuplicate(title, body)) {
        NSLog(@"[MeheryPush] skipped duplicate push title=%@", title);
        return;
    }
    MeheryShow(userInfo, title, body, images, 0);
}

static void MeheryDidReceive(id self, SEL cmd, UIApplication* application, NSDictionary* userInfo, void (^completion)(UIBackgroundFetchResult)) {
    if ([FIRApp defaultApp] != nil && [userInfo isKindOfClass:[NSDictionary class]]) {
        [[FIRMessaging messaging] appDidReceiveMessage:userInfo];
    }
    // Never post a local notification from didReceiveRemoteNotification.
    // APNs + NotificationService already displayed it while backgrounded/killed; willPresent
    // owns any foreground presentation. Showing again here is the duplicate the user sees.
    UIApplicationState state = application != nil ? application.applicationState : UIApplicationStateBackground;
    NSLog(@"[MeheryPush] didReceiveRemoteNotification state=%ld hasAlert=%d keys=%@",
          (long)state,
          (int)([userInfo isKindOfClass:[NSDictionary class]] && MeheryHasAlert(userInfo)),
          [userInfo isKindOfClass:[NSDictionary class]] ? [[userInfo allKeys] componentsJoinedByString:@","] : @"");
    if ([userInfo isKindOfClass:[NSDictionary class]]) {
        (void)MeheryAlreadyHandledPush(userInfo);
    }
    if (s_originalDidReceive != NULL) {
        s_originalDidReceive(self, cmd, application, userInfo, completion);
        return;
    }
    if (completion != nil) {
        completion(UIBackgroundFetchResultNewData);
    }
}

@interface MeheryPushDelegate : NSObject <UNUserNotificationCenterDelegate>
@end

@implementation MeheryPushDelegate

- (void)userNotificationCenter:(UNUserNotificationCenter*)center
       willPresentNotification:(UNNotification*)notification
         withCompletionHandler:(void (^)(UNNotificationPresentationOptions))completionHandler {
    NSDictionary* info = notification.request.content.userInfo;
    UNNotificationPresentationOptions shown = UNNotificationPresentationOptionBanner | UNNotificationPresentationOptionSound | UNNotificationPresentationOptionList;
    if (@available(iOS 14.0, *)) {
        shown = UNNotificationPresentationOptionBanner | UNNotificationPresentationOptionSound | UNNotificationPresentationOptionList;
    } else {
        shown = UNNotificationPresentationOptionAlert | UNNotificationPresentationOptionSound;
    }
    if ([info isKindOfClass:[NSDictionary class]] && [info[@"mehery_local"] boolValue]) {
        completionHandler(shown);
        return;
    }
    if ([info isKindOfClass:[NSDictionary class]]) {
        NSLog(@"[MeheryPush] will present keys=%@ attachments=%lu category=%@",
              [[info allKeys] componentsJoinedByString:@","],
              (unsigned long)notification.request.content.attachments.count,
              notification.request.content.categoryIdentifier ?: @"");
        if ([FIRApp defaultApp] != nil) {
            [[FIRMessaging messaging] appDidReceiveMessage:info];
        }
        (void)MeheryAlreadyHandledPush(info);
        // Always present the system/NSE notification once. Do not build a second local copy.
        completionHandler(shown);
        return;
    }
    completionHandler(shown);
}

- (void)userNotificationCenter:(UNUserNotificationCenter*)center
didReceiveNotificationResponse:(UNNotificationResponse*)response
         withCompletionHandler:(void (^)(void))completionHandler {
    NSDictionary* info = response.notification.request.content.userInfo;
    NSString* action = response.actionIdentifier;
    NSArray* images = [info[@"mehery_images"] isKindOfClass:[NSArray class]] ? info[@"mehery_images"] : nil;
    NSInteger index = [info[@"mehery_index"] respondsToSelector:@selector(integerValue)] ? [info[@"mehery_index"] integerValue] : 0;
    if (([action isEqualToString:@"mehery.prev"] || [action isEqualToString:@"mehery.next"]) && images.count > 1) {
        index = [action isEqualToString:@"mehery.next"] ? (index + 1) % images.count : (index - 1 + images.count) % images.count;
        NSString* title = MeheryFirst(info, @[@"title", @"message1"]) ?: response.notification.request.content.title;
        NSString* body = MeheryFirst(info, @[@"body", @"message", @"message2"]) ?: response.notification.request.content.body;
        if (title != nil) {
            NSRegularExpression* counter = [NSRegularExpression regularExpressionWithPattern:@"\\s*\\(\\d+/\\d+\\)\\s*$" options:0 error:nil];
            title = [counter stringByReplacingMatchesInString:title options:0 range:NSMakeRange(0, title.length) withTemplate:@""];
        }
        MeheryShow(info, title, body, images, index);
        completionHandler();
        return;
    }
    NSString* url = nil;
    if ([action isEqualToString:@"action1"] || [action isEqualToString:@"action2"] || [action isEqualToString:@"action3"]) {
        NSString* slot = [action stringByReplacingOccurrencesOfString:@"action" withString:@""];
        NSString* label = MeheryText(info[[NSString stringWithFormat:@"title%@", slot]]);
        NSString* machine = MeheryFirst(info, @[
            [NSString stringWithFormat:@"action%@", slot],
            [NSString stringWithFormat:@"button_id%@", slot]
        ]);
        url = MeheryText(info[[NSString stringWithFormat:@"url%@", slot]]);
        MeheryTrackPush(info, @"cta", label, machine);
    } else if ([action isEqualToString:UNNotificationDefaultActionIdentifier]) {
        url = MeheryOpenDestination(info);
        MeheryTrackPush(info, @"opened", url, nil);
    }
    MeheryOpenDestinationNow(url);
    completionHandler();
}

@end

static MeheryPushDelegate* s_delegate;

static void MeheryInstallDelegate(void) {
    if (s_delegate == nil) {
        s_delegate = [MeheryPushDelegate new];
    }
    [UNUserNotificationCenter currentNotificationCenter].delegate = s_delegate;
}

// Pre-register stable categories so Notification Center can show actions after relaunch.
static void MeheryRegisterDefaultCategories(void) {
    UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
    [center getNotificationCategoriesWithCompletionHandler:^(NSSet<UNNotificationCategory*>* existing) {
        NSMutableSet* categories = existing ? [existing mutableCopy] : [NSMutableSet set];
        void (^upsert)(UNNotificationCategory*) = ^(UNNotificationCategory* category) {
            NSMutableArray* remove = [NSMutableArray array];
            for (UNNotificationCategory* old in categories) {
                if ([old.identifier isEqualToString:category.identifier]) {
                    [remove addObject:old];
                }
            }
            for (UNNotificationCategory* old in remove) {
                [categories removeObject:old];
            }
            [categories addObject:category];
        };
        UNNotificationAction* prev = [UNNotificationAction actionWithIdentifier:@"mehery.prev" title:@"Previous" options:UNNotificationActionOptionNone];
        UNNotificationAction* next = [UNNotificationAction actionWithIdentifier:@"mehery.next" title:@"Next" options:UNNotificationActionOptionNone];
        upsert([UNNotificationCategory categoryWithIdentifier:@"CAROUSEL" actions:@[prev, next] intentIdentifiers:@[] options:UNNotificationCategoryOptionNone]);
        for (NSUInteger n = 1; n <= 3; n++) {
            NSMutableArray* actions = [NSMutableArray array];
            for (NSUInteger slot = 1; slot <= n; slot++) {
                NSString* title = [NSString stringWithFormat:@"Action %lu", (unsigned long)slot];
                [actions addObject:[UNNotificationAction actionWithIdentifier:[NSString stringWithFormat:@"action%lu", (unsigned long)slot]
                                                                        title:title
                                                                      options:UNNotificationActionOptionForeground]];
            }
            NSString* categoryId = [NSString stringWithFormat:@"mehery.cta.%lu", (unsigned long)n];
            upsert([UNNotificationCategory categoryWithIdentifier:categoryId actions:actions intentIdentifiers:@[] options:UNNotificationCategoryOptionNone]);
        }
        [center setNotificationCategories:categories];
        NSLog(@"[MeheryPush] registered default notification categories");
    }];
}

static void MeheryInstallHooks(void) {
    Class cls = NSClassFromString(@"UnityAppController");
    if (cls == Nil) {
        return;
    }
    SEL tokenSel = @selector(application:didRegisterForRemoteNotificationsWithDeviceToken:);
    Method tokenMethod = class_getInstanceMethod(cls, tokenSel);
    if (tokenMethod != NULL) {
        s_originalDidRegister = (void (*)(id, SEL, UIApplication*, NSData*))method_getImplementation(tokenMethod);
    }
    if (!class_addMethod(cls, tokenSel, (IMP)MeheryDidRegister, "v@:@@")) {
        method_setImplementation(tokenMethod, (IMP)MeheryDidRegister);
    }

    SEL receiveSel = @selector(application:didReceiveRemoteNotification:fetchCompletionHandler:);
    Method receiveMethod = class_getInstanceMethod(cls, receiveSel);
    if (receiveMethod != NULL) {
        s_originalDidReceive = (void (*)(id, SEL, UIApplication*, NSDictionary*, void (^)(UIBackgroundFetchResult)))method_getImplementation(receiveMethod);
    }
    if (!class_addMethod(cls, receiveSel, (IMP)MeheryDidReceive, "v@:@@?")) {
        method_setImplementation(receiveMethod, (IMP)MeheryDidReceive);
    }
}

__attribute__((constructor))
static void MeheryInstallTokenHook(void) {
    MeheryInstallDelegate();
    MeheryInstallHooks();
    [[UIDevice currentDevice] beginGeneratingDeviceOrientationNotifications];
}

extern "C" void MeherySetTrackContext(const char* server, const char* deviceId, const char* userId, const char* profileId, const char* sessionId, const char* channelId) {
    NSUserDefaults* defaults = [NSUserDefaults standardUserDefaults];
    [defaults setObject:server == NULL ? @"" : [NSString stringWithUTF8String:server] forKey:@"mehery_server_url"];
    [defaults setObject:deviceId == NULL ? @"" : [NSString stringWithUTF8String:deviceId] forKey:@"mehery_device_id"];
    [defaults setObject:userId == NULL ? @"" : [NSString stringWithUTF8String:userId] forKey:@"mehery_user_id"];
    [defaults setObject:profileId == NULL ? @"" : [NSString stringWithUTF8String:profileId] forKey:@"mehery_p_id"];
    [defaults setObject:sessionId == NULL ? @"" : [NSString stringWithUTF8String:sessionId] forKey:@"mehery_session_id"];
    [defaults setObject:channelId == NULL ? @"" : [NSString stringWithUTF8String:channelId] forKey:@"mehery_channel_id"];
}

extern "C" void MeheryClearPendingOpen(void) {
    [[NSUserDefaults standardUserDefaults] removeObjectForKey:@"mehery_pending_open"];
}

@interface MeheryInAppView : UIView <WKNavigationDelegate, WKScriptMessageHandler, UIGestureRecognizerDelegate>
@end

static CGRect MeheryInAppFrame(UIView* host, NSString* kind, NSString* align, int widthPct, int heightPct);

@interface MeheryExpandIcon : UIView
@end

@implementation MeheryExpandIcon

- (instancetype)initWithFrame:(CGRect)frame {
    self = [super initWithFrame:frame];
    if (self == nil) {
        return nil;
    }
    self.backgroundColor = UIColor.clearColor;
    self.opaque = NO;
    self.contentMode = UIViewContentModeRedraw;
    self.userInteractionEnabled = YES;
    return self;
}

- (void)drawRect:(CGRect)rect {
    CGFloat size = MIN(rect.size.width, rect.size.height);
    UIBezierPath* box = [UIBezierPath bezierPathWithRoundedRect:CGRectMake(0, 0, size, size) cornerRadius:size * 0.2];
    [[UIColor colorWithWhite:0 alpha:0.54] setFill];
    [box fill];
    UIBezierPath* glyph = [UIBezierPath bezierPath];
    CGFloat pad = size * 0.28;
    CGFloat right = size - pad;
    CGFloat top = pad;
    [glyph moveToPoint:CGPointMake(pad, pad + size * 0.16)];
    [glyph addLineToPoint:CGPointMake(pad, right)];
    [glyph addLineToPoint:CGPointMake(right, right)];
    [glyph addLineToPoint:CGPointMake(right, pad + size * 0.28)];
    [glyph moveToPoint:CGPointMake(size * 0.46, size * 0.54)];
    [glyph addLineToPoint:CGPointMake(right, top)];
    [glyph moveToPoint:CGPointMake(size * 0.58, top)];
    [glyph addLineToPoint:CGPointMake(right, top)];
    [glyph addLineToPoint:CGPointMake(right, size * 0.42)];
    glyph.lineWidth = MAX(2, size * 0.08);
    glyph.lineCapStyle = kCGLineCapRound;
    glyph.lineJoinStyle = kCGLineJoinRound;
    [[UIColor whiteColor] setStroke];
    [glyph stroke];
}

@end

static UIColor* MeheryParseColor(NSString* text, UIColor* fallback) {
    if (text.length == 0) {
        return fallback;
    }
    NSString* hex = text;
    if ([hex hasPrefix:@"0x"] || [hex hasPrefix:@"0X"]) {
        hex = [hex substringFromIndex:2];
    } else if ([hex hasPrefix:@"#"]) {
        hex = [hex substringFromIndex:1];
    }
    if (hex.length == 8) {
        hex = [hex substringFromIndex:2];
    }
    unsigned int value = 0;
    NSScanner* scanner = [NSScanner scannerWithString:hex];
    if (hex.length == 6 && [scanner scanHexInt:&value]) {
        return [UIColor colorWithRed:((value >> 16) & 0xff) / 255.0 green:((value >> 8) & 0xff) / 255.0 blue:(value & 0xff) / 255.0 alpha:1];
    }
    return fallback;
}

static NSString* MeheryBannerPage(NSString* html, NSString* align) {
    NSString* page = html ?: @"";
    NSString* place = [align containsString:@"bottom"] ? @"banner-bottom" : @"banner-top";
    page = [page stringByReplacingOccurrencesOfString:@"[[ALIGN]]" withString:place];
    NSString* css = @"<style id=\"mesend-banner-overrides\">"
        "html,body{margin:0;padding:0;height:100%;background:transparent !important;background-color:transparent !important;}"
        ".preview-wrapper,.pop-up-dimensions{background:transparent !important;background-color:transparent !important;"
        "box-shadow:none !important;position:static !important;inset:auto !important;transform:none !important;"
        "margin:0 !important;padding:0 !important;width:100% !important;max-width:100% !important;}"
        ".banner-wrapper{box-shadow:none !important;position:static !important;inset:auto !important;"
        "transform:none !important;margin:0 !important;padding:0 8px 0 16px !important;width:100% !important;max-width:100% !important;"
        "min-height:100% !important;display:flex !important;flex-direction:row !important;align-items:center !important;box-sizing:border-box !important;}"
        ".banner-text{box-shadow:none !important;position:static !important;inset:auto !important;"
        "transform:none !important;margin:0 !important;padding:0 !important;display:flex !important;flex-direction:column !important;justify-content:center !important;}"
        ".banner-image,.banner-media-item,img.banner-image{flex:0 0 auto !important;height:72px !important;width:auto !important;max-width:96px !important;object-fit:contain !important;}"
        ".close,.close-btn,.btn-close,.banner-close,.cross,[data-close],[data-dismiss]{display:none !important;}"
        "</style>";
    NSRange head = [page rangeOfString:@"<head>" options:NSCaseInsensitiveSearch];
    if (head.location != NSNotFound) {
        return [page stringByReplacingCharactersInRange:head withString:[@"<head>" stringByAppendingString:css]];
    }
    NSRange htmlTag = [page rangeOfString:@"<html" options:NSCaseInsensitiveSearch];
    if (htmlTag.location != NSNotFound) {
        NSRange end = [page rangeOfString:@">" options:0 range:NSMakeRange(htmlTag.location, page.length - htmlTag.location)];
        if (end.location != NSNotFound) {
            NSString* headBlock = [NSString stringWithFormat:@"><head>%@</head>", css];
            return [page stringByReplacingCharactersInRange:end withString:headBlock];
        }
    }
    return [NSString stringWithFormat:@"<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">%@</head><body>%@</body></html>", css, page];
}

static NSString* MeheryFirstImageURL(NSString* html) {
    if (html.length == 0 || [html rangeOfString:@"<video" options:NSCaseInsensitiveSearch].location != NSNotFound) {
        return nil;
    }
    NSString* text = [html stringByReplacingOccurrencesOfString:@"&quot;" withString:@"\""];
    text = [text stringByReplacingOccurrencesOfString:@"&#34;" withString:@"\""];
    text = [text stringByReplacingOccurrencesOfString:@"&amp;" withString:@"&"];
    NSRegularExpression* css = [NSRegularExpression regularExpressionWithPattern:@"url\\([\"']?(https?://[^\"')]+)" options:NSRegularExpressionCaseInsensitive error:nil];
    NSTextCheckingResult* hit = [css firstMatchInString:text options:0 range:NSMakeRange(0, text.length)];
    if (hit.numberOfRanges > 1) {
        return [text substringWithRange:[hit rangeAtIndex:1]];
    }
    NSRegularExpression* src = [NSRegularExpression regularExpressionWithPattern:@"src=[\"'](https?://[^\"']+)" options:NSRegularExpressionCaseInsensitive error:nil];
    hit = [src firstMatchInString:text options:0 range:NSMakeRange(0, text.length)];
    if (hit.numberOfRanges > 1) {
        return [text substringWithRange:[hit rangeAtIndex:1]];
    }
    return nil;
}

static UIImage* MeheryUprightImage(UIImage* source);
static UIImage* MeheryCropToArtwork(UIImage* source, UIColor** outFill);

static CGRect MeheryFitRect(CGSize image, CGRect area) {
    if (image.width < 1.0 || image.height < 1.0 || area.size.width < 1.0 || area.size.height < 1.0) {
        return area;
    }
    CGFloat scale = MIN(area.size.width / image.width, area.size.height / image.height);
    CGFloat width = floor(image.width * scale);
    CGFloat height = floor(image.height * scale);
    return CGRectMake(floor(area.origin.x + (area.size.width - width) * 0.5), floor(area.origin.y + (area.size.height - height) * 0.5), width, height);
}

@implementation MeheryInAppView {
    WKWebView* _web;
    UIButton* _backdrop;
    UIButton* _pipHit;
    UIButton* _expandClose;
    UIButton* _bannerClose;
    UIImageView* _photo;
    UIImage* _pipSource;
    MeheryExpandIcon* _expandIcon;
    NSString* _html;
    NSString* _kind;
    NSString* _align;
    int _widthPct;
    int _heightPct;
    BOOL _didLoad;
    BOOL _didClose;
    BOOL _tapOutside;
    BOOL _expanded;
    BOOL _draggable;
    BOOL _floaterDragged;
    NSTimeInterval _appearedAt;
}

- (instancetype)initWithHtml:(NSString*)html kind:(NSString*)kind align:(NSString*)align cross:(NSString*)cross crossBg:(NSString*)crossBg crossBorder:(NSString*)crossBorder draggable:(BOOL)draggable widthPct:(int)widthPct heightPct:(int)heightPct {
    self = [super initWithFrame:CGRectZero];
    if (self == nil) {
        return nil;
    }
    self.backgroundColor = UIColor.clearColor;
    _html = html ?: @"";
    _kind = kind ?: @"";
    _align = align ?: @"";
    _widthPct = widthPct;
    _heightPct = heightPct;
    _draggable = draggable && [_kind isEqualToString:@"floater"];
    _floaterDragged = NO;
    _tapOutside = [_kind isEqualToString:@"tooltip"] || [_kind isEqualToString:@"floater"] || [_kind isEqualToString:@"bottomsheet"] || [_kind isEqualToString:@"banner"];
    _backdrop = [UIButton buttonWithType:UIButtonTypeCustom];
    if ([_kind isEqualToString:@"roadblock"]) {
        self.backgroundColor = UIColor.blackColor;
        _backdrop.backgroundColor = UIColor.blackColor;
    } else {
        _backdrop.backgroundColor = [_kind isEqualToString:@"bottomsheet"] ? [UIColor colorWithWhite:0 alpha:0.45] : UIColor.clearColor;
    }
    // Inline is a strip over the game — let touches outside the strip fall through.
    if ([_kind isEqualToString:@"inline"]) {
        _backdrop.userInteractionEnabled = NO;
    }
    [_backdrop addTarget:self action:@selector(backdropTapped) forControlEvents:UIControlEventTouchUpInside];
    [self addSubview:_backdrop];
    WKUserContentController* controller = [WKUserContentController new];
    [controller addScriptMessageHandler:self name:@"InAppChannel"];
    WKWebViewConfiguration* configuration = [WKWebViewConfiguration new];
    configuration.userContentController = controller;
    configuration.allowsInlineMediaPlayback = YES;
    configuration.mediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypeNone;
    _web = [[WKWebView alloc] initWithFrame:CGRectZero configuration:configuration];
    _web.navigationDelegate = self;
    _web.opaque = NO;
    _web.backgroundColor = UIColor.clearColor;
    _web.scrollView.backgroundColor = UIColor.clearColor;
    // Hide until campaign background image is ready (avoids solid-color flash).
    _web.alpha = 0;
    if (@available(iOS 15.0, *)) {
        _web.underPageBackgroundColor = UIColor.clearColor;
    }
    _web.scrollView.bounces = NO;
    _web.scrollView.contentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentNever;
    if ([_kind isEqualToString:@"floater"]) {
        // Floater is a rounded rectangle (140×220), optionally draggable.
        _web.scrollView.scrollEnabled = NO;
        _web.layer.cornerRadius = 16;
        _web.layer.maskedCorners = kCALayerMinXMinYCorner | kCALayerMaxXMinYCorner | kCALayerMinXMaxYCorner | kCALayerMaxXMaxYCorner;
        _web.clipsToBounds = YES;
        if (_draggable) {
            _web.scrollView.scrollEnabled = NO;
            _web.scrollView.delaysContentTouches = NO;
            _web.scrollView.canCancelContentTouches = NO;
            UIPanGestureRecognizer* pan = [[UIPanGestureRecognizer alloc] initWithTarget:self action:@selector(floaterPanned:)];
            pan.delegate = self;
            pan.cancelsTouchesInView = NO;
            // Attach to the scroll view so drag works over HTML/video content.
            [_web.scrollView addGestureRecognizer:pan];
        }
    }
    if ([_kind isEqualToString:@"pip"]) {
        _web.scrollView.scrollEnabled = NO;
        _web.layer.cornerRadius = 16;
        _web.clipsToBounds = YES;
        _photo = [[UIImageView alloc] initWithFrame:CGRectZero];
        _photo.contentMode = UIViewContentModeScaleAspectFill;
        _photo.clipsToBounds = YES;
        _photo.layer.cornerRadius = 16;
        _photo.backgroundColor = UIColor.clearColor;
        _photo.hidden = YES;
        _appearedAt = [NSProcessInfo processInfo].systemUptime;
        [self addSubview:_photo];
        _pipHit = [UIButton buttonWithType:UIButtonTypeCustom];
        _pipHit.backgroundColor = UIColor.clearColor;
        [_pipHit addTarget:self action:@selector(pipTapped) forControlEvents:UIControlEventTouchUpInside];
        [self addSubview:_pipHit];
        // Compact PiP uses a visible 32pt expand control (not the close X).
        _expandIcon = [[MeheryExpandIcon alloc] initWithFrame:CGRectMake(0, 0, 32, 32)];
        _expandIcon.hidden = NO;
        _expandIcon.userInteractionEnabled = YES;
        [_expandIcon addGestureRecognizer:[[UITapGestureRecognizer alloc] initWithTarget:self action:@selector(pipTapped)]];
        [self addSubview:_expandIcon];
        _expandClose = [UIButton buttonWithType:UIButtonTypeCustom];
        UIColor* icon = MeheryParseColor(cross, UIColor.whiteColor);
        UIColor* background = MeheryParseColor(crossBg, [UIColor colorWithWhite:0 alpha:0.54]);
        _expandClose.backgroundColor = background;
        [_expandClose setTitle:@"×" forState:UIControlStateNormal];
        [_expandClose setTitleColor:icon forState:UIControlStateNormal];
        _expandClose.titleLabel.font = [UIFont systemFontOfSize:12 weight:UIFontWeightRegular];
        _expandClose.layer.cornerRadius = 12;
        _expandClose.clipsToBounds = YES;
        UIColor* border = MeheryParseColor(crossBorder, nil);
        if (crossBorder.length > 0 && border != nil) {
            _expandClose.layer.borderWidth = 1;
            _expandClose.layer.borderColor = border.CGColor;
        }
        _expandClose.hidden = YES;
        [_expandClose addTarget:self action:@selector(closeTapped) forControlEvents:UIControlEventTouchUpInside];
        [self addSubview:_expandClose];
    }
    if ([_kind isEqualToString:@"banner"]) {
        _web.scrollView.scrollEnabled = NO;
    }
    [self addSubview:_web];
    // Native overlay X for banner, roadblock, and bottomsheet.
    if ([_kind isEqualToString:@"banner"] || [_kind isEqualToString:@"roadblock"] || [_kind isEqualToString:@"bottomsheet"]) {
        _bannerClose = [UIButton buttonWithType:UIButtonTypeCustom];
        UIColor* icon = MeheryParseColor(cross, UIColor.whiteColor);
        UIColor* background = MeheryParseColor(crossBg, [UIColor colorWithWhite:0 alpha:0.54]);
        _bannerClose.backgroundColor = background;
        [_bannerClose setTitle:@"×" forState:UIControlStateNormal];
        [_bannerClose setTitleColor:icon forState:UIControlStateNormal];
        // Simple 24pt circle; thin ring only when campaign supplies a border color.
        CGFloat closeSide = 24.0;
        _bannerClose.titleLabel.font = [UIFont systemFontOfSize:12 weight:UIFontWeightRegular];
        _bannerClose.layer.cornerRadius = closeSide * 0.5;
        _bannerClose.clipsToBounds = YES;
        UIColor* border = MeheryParseColor(crossBorder, nil);
        if (crossBorder.length > 0 && border != nil) {
            _bannerClose.layer.borderWidth = 1.0;
            _bannerClose.layer.borderColor = border.CGColor;
        }
        [_bannerClose addTarget:self action:@selector(closeTapped) forControlEvents:UIControlEventTouchUpInside];
        [self addSubview:_bannerClose];
    }
    return self;
}

- (void)layoutSubviews {
    [super layoutSubviews];
    _backdrop.frame = self.bounds;
    if (_expanded && [_kind isEqualToString:@"pip"]) {
        // Full-phone resolution overlay (expand compact PiP to edge-to-edge).
        self.frame = self.superview != nil ? self.superview.bounds : self.frame;
        self.backgroundColor = UIColor.blackColor;
        _backdrop.backgroundColor = UIColor.blackColor;
        _backdrop.frame = self.bounds;
        _web.frame = self.bounds;
        _web.layer.cornerRadius = 0;
        _web.hidden = !_photo.hidden;
        _photo.frame = self.bounds;
        _photo.layer.cornerRadius = 0;
        // Expanded: fit full creative (Android-style) so edge text is not cropped.
        _photo.contentMode = UIViewContentModeScaleAspectFit;
        if (_photo.backgroundColor == nil || CGColorGetAlpha(_photo.backgroundColor.CGColor) < 0.01) {
            _photo.backgroundColor = UIColor.blackColor;
        }
        _pipHit.hidden = YES;
        _expandIcon.hidden = YES;
        _expandClose.hidden = NO;
        CGFloat top = self.safeAreaInsets.top + 8;
        _expandClose.frame = CGRectMake(self.bounds.size.width - 40, top, 24, 24);
        if (!_photo.hidden) {
            [self bringSubviewToFront:_photo];
        } else {
            [self bringSubviewToFront:_web];
        }
        [self bringSubviewToFront:_expandClose];
    } else {
        if (!(_floaterDragged && [_kind isEqualToString:@"floater"])) {
            _web.frame = MeheryInAppFrame(self, _kind, _align, _widthPct, _heightPct);
        }
        _photo.frame = _web.frame;
        _photo.layer.cornerRadius = 16;
        _photo.contentMode = UIViewContentModeScaleAspectFill;
        if ([_kind isEqualToString:@"pip"]) {
            _pipHit.frame = _web.frame;
            _pipHit.hidden = NO;
            _expandIcon.hidden = NO;
            _expandIcon.frame = CGRectMake(CGRectGetMaxX(_web.frame) - 40, CGRectGetMinY(_web.frame) + 8, 32, 32);
            if (!_photo.hidden) {
                [self bringSubviewToFront:_photo];
            }
            [self bringSubviewToFront:_pipHit];
            [self bringSubviewToFront:_expandIcon];
        }
        if (_bannerClose != nil) {
            if ([_kind isEqualToString:@"roadblock"]) {
                // Absolute phone top-right first; content is padded below this chip.
                CGFloat side = 24.0;
                CGFloat inset = 12.0;
                CGFloat top = self.safeAreaInsets.top + 2.0;
                _bannerClose.layer.cornerRadius = side * 0.5;
                _bannerClose.frame = CGRectMake(self.bounds.size.width - side - inset, top, side, side);
                [self bringSubviewToFront:_bannerClose];
            } else if ([_kind isEqualToString:@"bottomsheet"]) {
                // Bottomsheet close: top-right of the sheet, above video.
                _bannerClose.frame = CGRectMake(CGRectGetMaxX(_web.frame) - 32, CGRectGetMinY(_web.frame) + 8, 24, 24);
            } else {
                _bannerClose.frame = CGRectMake(CGRectGetMaxX(_web.frame) - 28, CGRectGetMinY(_web.frame) + 4, 24, 24);
            }
            [self bringSubviewToFront:_bannerClose];
        }
    }
    if (self.window != nil && _web.frame.size.width > 1 && _web.frame.size.height > 1) {
        [self loadIfNeeded];
    }
}

- (void)floaterPanned:(UIPanGestureRecognizer*)pan {
    if (!_draggable || ![_kind isEqualToString:@"floater"]) {
        return;
    }
    CGPoint delta = [pan translationInView:self];
    CGRect frame = _web.frame;
    CGFloat margin = 12;
    CGFloat minX = margin;
    CGFloat maxX = self.bounds.size.width - frame.size.width - margin;
    CGFloat minY = margin;
    CGFloat maxY = self.bounds.size.height - frame.size.height - margin;
    if (maxX < minX) maxX = minX;
    if (maxY < minY) maxY = minY;
    frame.origin.x = MIN(maxX, MAX(minX, frame.origin.x + delta.x));
    frame.origin.y = MIN(maxY, MAX(minY, frame.origin.y + delta.y));
    _web.frame = frame;
    _floaterDragged = YES;
    [pan setTranslation:CGPointZero inView:self];
}

- (BOOL)gestureRecognizer:(UIGestureRecognizer*)gestureRecognizer shouldRecognizeSimultaneouslyWithGestureRecognizer:(UIGestureRecognizer*)otherGestureRecognizer {
    return _draggable;
}

- (void)pipTapped {
    if (_expanded) {
        return;
    }
    if ([NSProcessInfo processInfo].systemUptime - _appearedAt < 0.35) {
        return;
    }
    _expanded = YES;
    _pipHit.hidden = YES;
    _expandIcon.hidden = YES;
    [self applyPipPhotoPresentation];
    if (self.superview != nil) {
        self.frame = self.superview.bounds;
        self.autoresizingMask = UIViewAutoresizingFlexibleWidth | UIViewAutoresizingFlexibleHeight;
        [self.superview bringSubviewToFront:self];
    }
    [self setNeedsLayout];
    [self layoutIfNeeded];
    if (!_web.hidden) {
        // Match Android expanded PiP: contain so title/copy in the creative stays on-screen.
        [_web evaluateJavaScript:
         @"(function(){try{var html=document.documentElement,body=document.body;if(!html||!body)return;"
         "html.style.margin='0';html.style.padding='0';html.style.width='100%';html.style.height='100%';html.style.overflow='hidden';html.style.background='#000';"
         "body.style.margin='0';body.style.padding='0';body.style.width='100%';body.style.height='100%';body.style.overflow='hidden';body.style.background='#000';"
         "body.style.transform='none';body.style.position='relative';"
         "var images=document.querySelectorAll('img,video');for(var i=0;i<images.length;i++){"
         "var m=images[i];m.style.position='absolute';m.style.left='0';m.style.top='0';m.style.right='0';m.style.bottom='0';"
         "m.style.width='100%';m.style.height='100%';m.style.maxWidth='none';m.style.maxHeight='none';"
         "m.style.objectFit='contain';m.style.objectPosition='center';}"
         "}catch(e){}})();"
         completionHandler:nil];
    }
}

- (void)didMoveToWindow {
    [super didMoveToWindow];
    if (self.window != nil && self.bounds.size.width > 1 && self.bounds.size.height > 1) {
        [self loadIfNeeded];
    }
}

- (void)loadIfNeeded {
    if (_didLoad) {
        return;
    }
    _didLoad = YES;
    if ([_kind isEqualToString:@"pip"]) {
        NSString* imageUrl = MeheryFirstImageURL(_html);
        NSURL* url = imageUrl.length > 0 ? [NSURL URLWithString:imageUrl] : nil;
        if (url != nil) {
            _photo.hidden = NO;
            _photo.backgroundColor = UIColor.clearColor;
            _web.hidden = YES;
            _expandIcon.hidden = NO;
            [self setNeedsLayout];
            __weak MeheryInAppView* weakSelf = self;
            [[[NSURLSession sharedSession] dataTaskWithURL:url completionHandler:^(NSData* data, NSURLResponse* response, NSError* error) {
                (void)response;
                (void)error;
                UIImage* image = data.length > 0 ? MeheryUprightImage([UIImage imageWithData:data]) : nil;
                dispatch_async(dispatch_get_main_queue(), ^{
                    MeheryInAppView* view = weakSelf;
                    if (view == nil) {
                        return;
                    }
                    if (image == nil) {
                        view->_web.hidden = NO;
                        view->_photo.hidden = YES;
                        view->_expandIcon.hidden = view->_expanded;
                        [view loadPage];
                        [view setNeedsLayout];
                        return;
                    }
                    view->_pipSource = image;
                    [view applyPipPhotoPresentation];
                    if (view.superview != nil) {
                        view.layer.zPosition = 2000;
                        [view.superview bringSubviewToFront:view];
                    }
                    [view setNeedsLayout];
                });
            }] resume];
            return;
        }
    }
    [self loadPage];
}

- (void)applyPipPhotoPresentation {
    if (_photo == nil || _pipSource == nil) {
        return;
    }
    if (_expanded) {
        // Same idea as Android cropToArtwork + FIT_CENTER: trim empty borders, never crop text.
        UIColor* fill = nil;
        UIImage* shown = MeheryCropToArtwork(_pipSource, &fill);
        _photo.image = shown ?: _pipSource;
        _photo.contentMode = UIViewContentModeScaleAspectFit;
        _photo.backgroundColor = fill ?: UIColor.blackColor;
        self.backgroundColor = _photo.backgroundColor;
        _backdrop.backgroundColor = _photo.backgroundColor;
    } else {
        _photo.image = _pipSource;
        _photo.contentMode = UIViewContentModeScaleAspectFill;
        _photo.backgroundColor = UIColor.clearColor;
    }
}

- (void)loadPage {
    NSString* page = _html ?: @"";
    if ([_kind isEqualToString:@"banner"]) {
        page = MeheryBannerPage(page, _align);
    } else if ([_kind isEqualToString:@"floater"]) {
        // Layout inside the 140×220 rounded card (not full device width).
        NSString* floaterCss =
            @"<meta name=\"viewport\" content=\"width=140, initial-scale=1, maximum-scale=1\">"
            "<style id=\"mehery-floater-fit\">"
            "html,body{margin:0 !important;padding:0 !important;width:100% !important;height:100% !important;"
            "overflow:hidden !important;background:transparent !important;background-color:transparent !important;"
            "border-radius:16px !important;}"
            "#mehery-campaign-bg-layer{display:none !important;}"
            "img,video,.hero-video{position:absolute !important;left:0 !important;top:0 !important;right:0 !important;bottom:0 !important;"
            "width:100% !important;height:100% !important;max-width:none !important;max-height:none !important;"
            "object-fit:cover !important;object-position:center center !important;margin:0 !important;padding:0 !important;"
            "background:transparent !important;border-radius:16px !important;}"
            "</style>";
        NSString* lower = page.lowercaseString;
        if ([lower rangeOfString:@"<head>"].location != NSNotFound) {
            NSRange head = [lower rangeOfString:@"<head>"];
            page = [page stringByReplacingCharactersInRange:NSMakeRange(head.location, head.length) withString:[@"<head>" stringByAppendingString:floaterCss]];
        } else if ([lower rangeOfString:@"<html"].location != NSNotFound) {
            NSRange htmlTag = [page rangeOfString:@"<html" options:NSCaseInsensitiveSearch];
            NSRange close = [page rangeOfString:@">" options:0 range:NSMakeRange(htmlTag.location, page.length - htmlTag.location)];
            if (close.location != NSNotFound) {
                page = [page stringByReplacingCharactersInRange:NSMakeRange(close.location + 1, 0) withString:[@"<head>" stringByAppendingString:[floaterCss stringByAppendingString:@"</head>"]]];
            }
        } else {
            page = [NSString stringWithFormat:@"<!DOCTYPE html><html><head>%@</head><body>%@</body></html>", floaterCss, page];
        }
    } else if ([page rangeOfString:@"<html" options:NSCaseInsensitiveSearch].location == NSNotFound) {
        page = [NSString stringWithFormat:@"<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1\"><style>html,body{margin:0;padding:0;width:100%%;height:100%%;background:transparent;}</style></head><body>%@</body></html>", page];
    }
    [_web loadHTMLString:page baseURL:[NSURL URLWithString:@"https://localhost/"]];
}

- (void)closeTapped {
    if (_didClose) {
        return;
    }
    _didClose = YES;
    UnitySendMessage("MeheryPush", "OnInAppClosed", "");
    [self removeFromSuperview];
}

- (void)backdropTapped {
    if (_tapOutside) {
        [self closeTapped];
    }
}

- (void)userContentController:(WKUserContentController*)userContentController didReceiveScriptMessage:(WKScriptMessage*)message {
    NSString* body = [message.body isKindOfClass:[NSString class]] ? (NSString*)message.body : @"";
    // CTA posts JSON {event,data:{label,value}}; plain http(s) is link navigation.
    if ([body hasPrefix:@"{"] || [body hasPrefix:@"http://"] || [body hasPrefix:@"https://"]) {
        UnitySendMessage("MeheryPush", "OnInAppLink", body.UTF8String);
        [self removeFromSuperview];
        return;
    }
    [self closeTapped];
}

- (void)webView:(WKWebView*)webView didFinishNavigation:(WKNavigation*)navigation {
    NSString* script = @"(function(){"
        "function meheryPost(msg){if(window.webkit&&window.webkit.messageHandlers&&window.webkit.messageHandlers.InAppChannel){window.webkit.messageHandlers.InAppChannel.postMessage(msg);}}"
        "function meheryCtaUrl(el){if(!el)return '';var u=el.getAttribute('data-url')||el.getAttribute('data-href')||el.getAttribute('href')||el.getAttribute('formaction')||el.getAttribute('value')||'';if(!u&&el.dataset){u=el.dataset.url||el.dataset.href||'';}if(!u){var a=el.closest&&el.closest('a[href]');if(a)u=a.getAttribute('href')||'';}if(!u){var nested=el.querySelector&&el.querySelector('a[href]');if(nested)u=nested.getAttribute('href')||'';}return (u||'').trim();}"
        "function meheryCtaPost(eventType,lab,val){var v=(val||'').toString().trim();var l=(lab||'').toString().trim();"
        "if(v.indexOf('http://')===0||v.indexOf('https://')===0){meheryPost(JSON.stringify({event:eventType||'cta',timestamp:Date.now(),data:{url:'',label:l,value:v}}));}"
        "else{meheryPost('close');}}"
        "function meheryPrimaryCtaLabel(){var b=document.querySelector('button.cta,a.cta,.cta-btn,.banner-cta,[data-cta]');"
        "return b?((b.innerText||b.textContent||'').trim()):'';}"
        "window.handleClick=function(eventType,lab,val){var l=(lab||'').toString().trim()||meheryPrimaryCtaLabel();meheryCtaPost(eventType,l,val);};"
        "document.addEventListener('click',function(e){var t=e.target;if(!t||!t.closest)return;"
        "if(t.closest('.close,.close-btn,.btn-close,.banner-close,.cross,[data-close],[data-dismiss]')){e.preventDefault();meheryPost('close');return;}"
        "var video=t.closest('video,.hero-video');"
        "if(video){var wrap=video.closest('a[href]');var url=meheryCtaUrl(wrap)||meheryCtaUrl(video);"
        "if(!url){var cta=document.querySelector('button.cta,a.cta,.cta-btn,.banner-cta,[data-cta]');url=meheryCtaUrl(cta);}"
        "if(url){e.preventDefault();e.stopPropagation();meheryCtaPost('cta',meheryPrimaryCtaLabel(),url);}return;}"
        "var button=t.closest('button.cta,.cta,.cta-btn,.banner-cta,[data-cta],a.cta');"
        "if(!button)return;"
        "var url=meheryCtaUrl(button);"
        "var lab=(button.innerText||button.textContent||'').trim()||meheryPrimaryCtaLabel();"
        "e.preventDefault();"
        "meheryCtaPost('cta',lab,url);"
        "},true);"
        "})();";
    if ([_kind isEqualToString:@"banner"] || [_kind isEqualToString:@"bottomsheet"] || [_kind isEqualToString:@"roadblock"]) {
        // Native overlay X; hide HTML closes so video cannot cover a faint in-page X.
        script = [script stringByAppendingString:@"(function(){var nodes=document.querySelectorAll('.close,.close-btn,.btn-close,.banner-close,.cross,.x,[data-close],[data-dismiss]');for(var i=0;i<nodes.length;i++){nodes[i].style.setProperty('display','none','important');}})();"];
    }
    if ([_kind isEqualToString:@"roadblock"]) {
        // Roadblock: keep admin text + CTA visible; carousel stays in-flow with dark dots under media.
        script = [script stringByAppendingString:
            @"(function(){"
            "var bg=document.getElementById('mehery-campaign-bg-layer');"
            "if(bg){bg.style.setProperty('position','fixed','important');bg.style.setProperty('inset','0','important');"
            "bg.style.setProperty('width','100%','important');bg.style.setProperty('height','100%','important');"
            "bg.style.setProperty('background-size','cover','important');bg.style.setProperty('background-position','center','important');}"
            "document.documentElement.style.setProperty('overflow','auto','important');"
            "if(document.body){document.body.style.setProperty('overflow','auto','important');}"
            "var clearTop='calc(env(safe-area-inset-top, 0px) + 36px)';"
            "var skip={'mehery-campaign-bg-layer':1,'mehery-roadblock-x':1,'mehery-video-carousel':1};"
            "var kids=document.body?document.body.children:[];"
            "for(var k=0;k<kids.length;k++){var el=kids[k];if(!el||!el.tagName)continue;"
            "var id=el.id||'';var tag=(el.tagName||'').toLowerCase();"
            "if(skip[id]||tag==='style'||tag==='script')continue;"
            "el.style.setProperty('padding-top',clearTop,'important');el.style.setProperty('box-sizing','border-box','important');"
            "el.style.setProperty('padding-left','0','important');el.style.setProperty('padding-right','0','important');"
            "el.style.setProperty('position','relative','important');el.style.setProperty('z-index','3','important');}"
            "var textNodes=document.querySelectorAll('.l1,.l2,.l3,.title,.lines,h1,h2,p,a,.cta,button.cta,a.cta,.actions');"
            "for(var t=0;t<textNodes.length;t++){textNodes[t].style.setProperty('visibility','visible','important');"
            "textNodes[t].style.setProperty('opacity','1','important');textNodes[t].style.setProperty('z-index','3','important');"
            "textNodes[t].style.setProperty('position','relative','important');"
            "textNodes[t].style.setProperty('padding-left','16px','important');textNodes[t].style.setProperty('padding-right','16px','important');}"
            "var imgs=document.querySelectorAll('img:not(.mehery-full-image)');"
            "for(var i=0;i<imgs.length;i++){var im=imgs[i];"
            "im.style.setProperty('object-fit','contain','important');"
            "im.style.setProperty('max-height','55vh','important');im.style.setProperty('width','100%','important');"
            "im.style.setProperty('height','auto','important');im.style.setProperty('position','relative','important');}"
            "var nodes=Array.prototype.slice.call(document.querySelectorAll('video,.hero-video'));"
            "function styleInFlow(v){"
            "v.style.setProperty('position','relative','important');"
            "v.style.setProperty('left','0','important');v.style.setProperty('right','0','important');"
            "v.style.setProperty('top','auto','important');v.style.setProperty('bottom','auto','important');"
            "v.style.setProperty('width','100%','important');v.style.setProperty('max-width','100%','important');"
            "v.style.setProperty('max-height','58vh','important');v.style.setProperty('height','auto','important');"
            "v.style.setProperty('margin','8px 0','important');v.style.setProperty('padding','0','important');"
            "v.style.setProperty('object-fit','contain','important');"
            "v.style.setProperty('display','block','important');v.style.setProperty('z-index','2','important');"
            "v.style.setProperty('box-sizing','border-box','important');}"
            "if(nodes.length>1){"
            "if(window.__meheryVidCarouselV4)return;window.__meheryVidCarouselV4=1;"
            "var wrap=document.getElementById('mehery-video-carousel');"
            "if(!wrap){wrap=document.createElement('div');wrap.id='mehery-video-carousel';"
            "wrap.style.cssText='position:relative;width:100%;max-width:100%;margin:0;padding:0;display:flex;flex-direction:column;align-items:stretch;z-index:2;touch-action:pan-y;box-sizing:border-box;';"
            "var host=nodes[0].parentNode;if(host){host.insertBefore(wrap,nodes[0]);}else{document.body.appendChild(wrap);}"
            "for(var i=0;i<nodes.length;i++){wrap.appendChild(nodes[i]);}}"
            "var hideDots=document.querySelectorAll('.carousel-dots,.swiper-pagination,.slider-dots,.slick-dots,.dots');"
            "for(var h=0;h<hideDots.length;h++){if(hideDots[h].id!=='mehery-carousel-dots'){hideDots[h].style.setProperty('display','none','important');}}"
            "var dots=document.getElementById('mehery-carousel-dots');"
            "if(!dots){dots=document.createElement('div');dots.id='mehery-carousel-dots';wrap.appendChild(dots);}"
            "else if(dots.parentNode!==wrap){wrap.appendChild(dots);}"
            "dots.style.cssText='display:flex !important;gap:8px;justify-content:center;align-items:center;margin:10px auto 4px;z-index:5;min-height:12px;position:relative;visibility:visible;opacity:1;';"
            "var idx=0,busy=false,watchdog=null,startX=0;"
            "function clearWatch(){if(watchdog){clearTimeout(watchdog);watchdog=null;}}"
            "function goTo(n){if(busy)return;busy=true;clearWatch();idx=((n%nodes.length)+nodes.length)%nodes.length;paint();setTimeout(function(){busy=false;},350);}"
            "function goNext(){goTo(idx+1);}function goPrev(){goTo(idx-1);}"
            "function armWatch(){clearWatch();watchdog=setTimeout(function(){goNext();},4000);}"
            "function syncDots(){dots.innerHTML='';for(var d=0;d<nodes.length;d++){var s=document.createElement('span');"
            "s.className=(d===idx)?'active':'';"
            "s.style.cssText='width:8px;height:8px;border-radius:50%;display:inline-block;background:'+(d===idx?'#222':'rgba(0,0,0,.28)')+';';"
            "(function(di){s.onclick=function(ev){if(ev)ev.stopPropagation();goTo(di);};})(d);dots.appendChild(s);}}"
            "function paint(){for(var i=0;i<nodes.length;i++){var on=(i===idx);var v=nodes[i];styleInFlow(v);"
            "v.style.setProperty('display',on?'block':'none','important');"
            "v.removeAttribute('loop');v.loop=false;v.muted=true;v.playsInline=true;v.setAttribute('playsinline','');v.controls=false;"
            "if(on){try{v.currentTime=0;}catch(e){}var p=v.play();if(p&&p.catch)p.catch(function(){});}else{try{v.pause();}catch(e){}}}"
            "syncDots();armWatch();}"
            "wrap.addEventListener('touchstart',function(e){if(!e.changedTouches||!e.changedTouches.length)return;startX=e.changedTouches[0].clientX;},{passive:true});"
            "wrap.addEventListener('touchend',function(e){if(!e.changedTouches||!e.changedTouches.length)return;"
            "var dx=e.changedTouches[0].clientX-startX;if(Math.abs(dx)<40)return;if(dx<0)goNext();else goPrev();},{passive:true});"
            "paint();return;}"
            "for(var i=0;i<nodes.length;i++){styleInFlow(nodes[i]);}"
            "})();"];
    }
    if ([_kind isEqualToString:@"pip"]) {
        NSString* fit = _expanded ? @"contain" : @"cover";
        NSString* bg = _expanded ? @"#000" : @"transparent";
        script = [script stringByAppendingString:[NSString stringWithFormat:
            @"(function(){try{var html=document.documentElement,body=document.body;"
            "if(html){html.style.margin='0';html.style.padding='0';html.style.width='100%%';html.style.height='100%%';html.style.overflow='hidden';html.style.background='%@';}"
            "if(body){body.style.margin='0';body.style.padding='0';body.style.width='100%%';body.style.height='100%%';body.style.overflow='hidden';body.style.background='%@';}"
            "var images=document.querySelectorAll('img,video');for(var i=0;i<images.length;i++){var m=images[i];"
            "m.style.position='absolute';m.style.left='0';m.style.top='0';m.style.right='0';m.style.bottom='0';"
            "m.style.width='100%%';m.style.height='100%%';m.style.maxWidth='none';m.style.maxHeight='none';"
            "m.style.objectFit='%@';m.style.objectPosition='center';}"
            "}catch(e){}})();", bg, bg, fit]];
    }
    if ([_kind isEqualToString:@"floater"]) {
        // Fill the 140×220 card; center-crop video/image so template edges are not empty/cropped oddly.
        script = [script stringByAppendingString:
            @"(function(){try{var html=document.documentElement,body=document.body;"
            "if(html){html.style.setProperty('margin','0','important');html.style.setProperty('padding','0','important');"
            "html.style.setProperty('width','100%','important');html.style.setProperty('height','100%','important');"
            "html.style.setProperty('overflow','hidden','important');html.style.setProperty('background','transparent','important');}"
            "if(body){body.style.setProperty('margin','0','important');body.style.setProperty('padding','0','important');"
            "body.style.setProperty('width','100%','important');body.style.setProperty('height','100%','important');"
            "body.style.setProperty('overflow','hidden','important');body.style.setProperty('background','transparent','important');"
            "body.style.setProperty('background-image','none','important');}"
            "var layer=document.getElementById('mehery-campaign-bg-layer');if(layer&&layer.parentNode){layer.parentNode.removeChild(layer);}"
            "var media=document.querySelectorAll('img,video,.hero-video');"
            "for(var i=0;i<media.length;i++){var m=media[i];"
            "m.controls=false;m.removeAttribute('controls');m.muted=true;m.playsInline=true;m.setAttribute('playsinline','');"
            "m.style.setProperty('position','absolute','important');m.style.setProperty('left','0','important');"
            "m.style.setProperty('top','0','important');m.style.setProperty('right','0','important');m.style.setProperty('bottom','0','important');"
            "m.style.setProperty('width','100%','important');m.style.setProperty('height','100%','important');"
            "m.style.setProperty('max-width','none','important');m.style.setProperty('max-height','none','important');"
            "m.style.setProperty('object-fit','cover','important');m.style.setProperty('object-position','center center','important');"
            "m.style.setProperty('margin','0','important');m.style.setProperty('padding','0','important');"
            "m.style.setProperty('background','transparent','important');"
            "try{var p=m.play&&m.play();if(p&&p.catch)p.catch(function(){});}catch(e){}}"
            "}"
            "}catch(e){}})();"];
    }
    if ([_kind isEqualToString:@"inline"]) {
        script = [script stringByAppendingString:
            @"(function(){try{var html=document.documentElement,body=document.body;"
            "if(html){html.style.setProperty('background','transparent','important');html.style.setProperty('background-color','transparent','important');html.style.setProperty('background-image','none','important');}"
            "if(body){body.style.setProperty('background','transparent','important');body.style.setProperty('background-color','transparent','important');body.style.setProperty('background-image','none','important');}"
            "var layer=document.getElementById('mehery-campaign-bg-layer');if(layer&&layer.parentNode){layer.parentNode.removeChild(layer);}"
            "}catch(e){}})();"];
    }
    // Wait for campaign background image (if any), mark ready, then reveal (no solid-color flash).
    script = [script stringByAppendingString:
        @"(function(){function mark(){try{document.documentElement.classList.add('mehery-bg-ready');if(document.body)document.body.classList.add('mehery-bg-ready');}catch(e){}}"
        "return new Promise(function(resolve){try{"
        "var urls={},nodes=document.querySelectorAll('html,body,#mehery-campaign-bg-layer,.sheet,.preview-wrapper,.pop-up-dimensions,.banner-wrapper,.inline-wrapper,.inline-card,.roadblock-wrapper,.bottomsheet-wrapper');"
        "for(var i=0;i<nodes.length;i++){var bi=window.getComputedStyle(nodes[i]).backgroundImage||'';"
        "var m=bi.match(/url\\([\"']?(https?:\\/\\/[^\"')]+)[\"']?\\)/i);if(m&&m[1])urls[m[1]]=1;}"
        "var imgs=document.querySelectorAll('img[src]');for(var j=0;j<imgs.length;j++){if(imgs[j].src&&imgs[j].src.indexOf('http')===0)urls[imgs[j].src]=1;}"
        "var list=Object.keys(urls);if(!list.length){mark();resolve('none');return;}"
        "var left=list.length,done=false;function finish(){if(done)return;done=true;mark();resolve('ok');}"
        "setTimeout(finish,2200);"
        "list.forEach(function(u){var img=new Image();img.onload=function(){if(--left<=0)finish();};img.onerror=function(){if(--left<=0)finish();};img.src=u;});"
        "}catch(e){mark();resolve('err');}});})();"];
    __weak MeheryInAppView* weakSelf = self;
    void (^reveal)(void) = ^{
        MeheryInAppView* view = weakSelf;
        if (view == nil || view->_web == nil) {
            return;
        }
        if (view->_web.alpha > 0.95) {
            return;
        }
        [UIView animateWithDuration:0.12 animations:^{
            view->_web.alpha = 1;
        }];
    };
    [webView evaluateJavaScript:script completionHandler:^(id result, NSError* error) {
        (void)result;
        (void)error;
        reveal();
    }];
    // Safety: never leave the overlay invisible if JS promise handling fails.
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(2.4 * NSEC_PER_SEC)), dispatch_get_main_queue(), reveal);
}

- (void)webView:(WKWebView*)webView decidePolicyForNavigationAction:(WKNavigationAction*)navigationAction decisionHandler:(void (^)(WKNavigationActionPolicy))decisionHandler {
    NSURL* url = navigationAction.request.URL;
    if (navigationAction.navigationType == WKNavigationTypeLinkActivated && [url.scheme hasPrefix:@"http"]) {
        UnitySendMessage("MeheryPush", "OnInAppLink", url.absoluteString.UTF8String);
        decisionHandler(WKNavigationActionPolicyCancel);
        [self removeFromSuperview];
        return;
    }
    decisionHandler(WKNavigationActionPolicyAllow);
}

@end

static MeheryInAppView* s_inApp;

extern "C" UIView* UnityGetGLView(void);

static UIImage* MeheryUprightImage(UIImage* source) {
    if (source == nil || source.imageOrientation == UIImageOrientationUp) {
        return source;
    }
    UIGraphicsBeginImageContextWithOptions(source.size, NO, source.scale);
    [source drawInRect:CGRectMake(0, 0, source.size.width, source.size.height)];
    UIImage* image = UIGraphicsGetImageFromCurrentImageContext();
    UIGraphicsEndImageContext();
    return image ?: source;
}

// Port of Android cropToArtwork: trim near-uniform border so FIT shows more creative without clipping text.
static UIImage* MeheryCropToArtwork(UIImage* source, UIColor** outFill) {
    if (outFill != nil) {
        *outFill = UIColor.blackColor;
    }
    if (source == nil) {
        return nil;
    }
    CGImageRef cg = source.CGImage;
    if (cg == nil) {
        return source;
    }
    size_t width = CGImageGetWidth(cg);
    size_t height = CGImageGetHeight(cg);
    if (width < 2 || height < 2) {
        return source;
    }
    CGColorSpaceRef space = CGColorSpaceCreateDeviceRGB();
    size_t bytesPerRow = width * 4;
    unsigned char* pixels = (unsigned char*)calloc(height * bytesPerRow, 1);
    if (pixels == nil || space == nil) {
        if (space != nil) CGColorSpaceRelease(space);
        free(pixels);
        return source;
    }
    CGContextRef ctx = CGBitmapContextCreate(pixels, width, height, 8, bytesPerRow, space, kCGImageAlphaPremultipliedLast | kCGBitmapByteOrder32Big);
    CGColorSpaceRelease(space);
    if (ctx == nil) {
        free(pixels);
        return source;
    }
    CGContextDrawImage(ctx, CGRectMake(0, 0, width, height), cg);
    CGContextRelease(ctx);

    #define MEHERY_PX(x, y) (pixels + ((y) * bytesPerRow) + ((x) * 4))
    int samples[6][2] = {{1,1},{(int)width-2,1},{1,(int)height-2},{(int)width-2,(int)height-2},{(int)width/2,1},{(int)width/2,(int)height-2}};
    long red = 0, green = 0, blue = 0;
    int count = 0;
    for (int i = 0; i < 6; i++) {
        unsigned char* p = MEHERY_PX(samples[i][0], samples[i][1]);
        if (p[3] < 128) continue;
        red += p[0]; green += p[1]; blue += p[2];
        count++;
    }
    int baseR = count > 0 ? (int)(red / count) : 0;
    int baseG = count > 0 ? (int)(green / count) : 0;
    int baseB = count > 0 ? (int)(blue / count) : 0;
    if (outFill != nil) {
        *outFill = [UIColor colorWithRed:baseR / 255.0 green:baseG / 255.0 blue:baseB / 255.0 alpha:1.0];
    }
    int step = (int)MAX(1, MIN((int)width, (int)height) / 240);
    int minX = (int)width, minY = (int)height, maxX = 0, maxY = 0;
    for (int y = 0; y < (int)height; y += step) {
        for (int x = 0; x < (int)width; x += step) {
            unsigned char* p = MEHERY_PX(x, y);
            if (p[3] < 128) continue;
            int distance = abs((int)p[0] - baseR) + abs((int)p[1] - baseG) + abs((int)p[2] - baseB);
            if (distance < 48) continue;
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        }
    }
    #undef MEHERY_PX
    if (maxX <= minX || maxY <= minY) {
        free(pixels);
        return source;
    }
    int padX = MAX(step * 2, (maxX - minX) / 12);
    int padY = MAX(step * 2, (maxY - minY) / 12);
    minX = MAX(0, minX - padX);
    minY = MAX(0, minY - padY);
    maxX = MIN((int)width - 1, maxX + padX);
    maxY = MIN((int)height - 1, maxY + padY);
    free(pixels);
    if (maxX - minX > (int)width * 0.9f && maxY - minY > (int)height * 0.9f) {
        return source;
    }
    CGRect crop = CGRectMake(minX, minY, maxX - minX + 1, maxY - minY + 1);
    CGImageRef cropped = CGImageCreateWithImageInRect(cg, crop);
    if (cropped == nil) {
        return source;
    }
    UIImage* image = [UIImage imageWithCGImage:cropped scale:source.scale orientation:UIImageOrientationUp];
    CGImageRelease(cropped);
    return image ?: source;
}

static CGAffineTransform MeheryContentRotation(int orient) {
    if (orient == 2) return CGAffineTransformMakeRotation((CGFloat)M_PI);
    if (orient == 3) return CGAffineTransformMakeRotation((CGFloat)M_PI_2);
    if (orient == 4) return CGAffineTransformMakeRotation((CGFloat)-M_PI_2);
    return CGAffineTransformIdentity;
}

static int MeheryHold(UIView* host) {
    [[UIDevice currentDevice] beginGeneratingDeviceOrientationNotifications];
    UIDeviceOrientation device = UIDevice.currentDevice.orientation;
    if (device == UIDeviceOrientationLandscapeLeft) return 3;
    if (device == UIDeviceOrientationLandscapeRight) return 4;
    if (device == UIDeviceOrientationPortraitUpsideDown) return 2;
    if (device == UIDeviceOrientationPortrait) return 1;
    int unity = (int)UnityCurrentOrientation();
    if (unity == 2 || unity == 3 || unity == 4) return unity;
    UIWindow* window = host.window;
    if (window.windowScene != nil) {
        UIInterfaceOrientation face = window.windowScene.interfaceOrientation;
        if (face == UIInterfaceOrientationLandscapeRight) return 3;
        if (face == UIInterfaceOrientationLandscapeLeft) return 4;
        if (face == UIInterfaceOrientationPortraitUpsideDown) return 2;
    }
    return 1;
}

static void MeheryPlaceOnScreen(UIView* view, UIView* gl) {
    UIWindow* window = gl.window;
    if (window == nil) {
        for (UIScene* scene in UIApplication.sharedApplication.connectedScenes) {
            if (![scene isKindOfClass:[UIWindowScene class]]) continue;
            for (UIWindow* candidate in ((UIWindowScene*)scene).windows) {
                if (candidate.isKeyWindow) window = candidate;
            }
        }
    }
    UIView* host = window != nil ? window : gl;
    CGPoint center = CGPointMake(CGRectGetMidX(host.bounds), CGRectGetMidY(host.bounds));
    view.transform = CGAffineTransformIdentity;
    BOOL hostLandscape = host.bounds.size.width > host.bounds.size.height + 1.0;
    int hold = MeheryHold(host);
    if (!hostLandscape && hold != 1) {
        view.transform = MeheryContentRotation(hold);
        view.bounds = CGRectMake(0, 0, host.bounds.size.height, host.bounds.size.width);
    } else {
        view.bounds = host.bounds;
    }
    [host addSubview:view];
    view.center = center;
    view.layer.zPosition = 2000;
    [host bringSubviewToFront:view];
    NSLog(@"[MeheryPush] place hold=%d host=%@ bounds=%@", hold, NSStringFromCGRect(host.bounds), NSStringFromCGRect(view.bounds));
}

static CGRect MeheryInAppFrame(UIView* host, NSString* kind, NSString* align, int widthPct, int heightPct) {
    CGRect bounds = host.bounds;
    CGFloat width = bounds.size.width;
    CGFloat height = bounds.size.height;
    CGFloat top = host.safeAreaInsets.top;
    if ([kind isEqualToString:@"tooltip"]) {
        // Default: centered card with room for the bottom arrow.
        CGFloat cardWidth = MIN(300, width - 32);
        CGFloat cardHeight = 190;
        CGFloat margin = 16;
        CGFloat x = (width - cardWidth) * 0.5f;
        CGFloat y = (height - cardHeight) * 0.5f;
        if ([align containsString:@"left"]) x = margin;
        else if ([align containsString:@"right"]) x = width - cardWidth - margin;
        if ([align containsString:@"top"]) y = top + margin;
        else if ([align containsString:@"bottom"]) y = height - cardHeight - margin;
        return CGRectMake(x, y, cardWidth, cardHeight);
    }
    if ([kind isEqualToString:@"floater"]) {
        // Floater: rounded rectangle 140×220 with 12pt margin.
        CGFloat cardWidth = 140;
        CGFloat cardHeight = 220;
        CGFloat margin = 12;
        CGFloat x = width - cardWidth - margin;
        CGFloat y = top + margin;
        if ([align containsString:@"left"]) x = margin;
        else if (![align containsString:@"right"]) x = (width - cardWidth) * 0.5f;
        if ([align containsString:@"bottom"]) y = height - cardHeight - margin;
        else if (![align containsString:@"top"] && [align containsString:@"center"]) y = (height - cardHeight) * 0.5f;
        return CGRectMake(x, y, cardWidth, cardHeight);
    }
    if ([kind isEqualToString:@"banner"]) {
        CGFloat bannerTop = width > height ? 0 : top;
        return CGRectMake(0, bannerTop, width, 100);
    }
    if ([kind isEqualToString:@"pip"]) {
        CGFloat cardWidth = 120;
        CGFloat cardHeight = 200;
        CGFloat margin = 12;
        CGFloat x = width - cardWidth - margin;
        CGFloat y = height - cardHeight - margin;
        if ([align containsString:@"left"]) x = margin;
        else if (![align containsString:@"right"]) x = (width - cardWidth) * 0.5f;
        if ([align containsString:@"top"]) y = top + margin;
        else if (![align containsString:@"bottom"]) y = (height - cardHeight) * 0.5f;
        return CGRectMake(x, y, cardWidth, cardHeight);
    }
    if ([kind isEqualToString:@"bottomsheet"]) {
        return CGRectMake(0, height * 0.4f, width, height * 0.6f);
    }
    if ([kind isEqualToString:@"inline"]) {
        // Always centered; L/R margins; width/height from admin % when provided.
        CGFloat sideMargin = 16;
        CGFloat maxW = MAX(120, width - sideMargin * 2);
        CGFloat maxH = MAX(80, height * 0.5f);
        CGFloat cardWidth = maxW;
        CGFloat cardHeight = 140;
        if (widthPct > 0 && widthPct <= 100) {
            cardWidth = floor(width * (widthPct / 100.0f));
        }
        if (heightPct > 0 && heightPct <= 100) {
            cardHeight = floor(height * (heightPct / 100.0f));
        }
        cardWidth = MAX(120, MIN(cardWidth, maxW));
        cardHeight = MAX(80, MIN(cardHeight, maxH));
        CGFloat x = floor((width - cardWidth) * 0.5f);
        CGFloat y = floor((height - cardHeight) * 0.5f);
        return CGRectMake(x, y, cardWidth, cardHeight);
    }
    return bounds;
}

extern "C" void MeheryHideInApp(void) {
    dispatch_async(dispatch_get_main_queue(), ^{
        [s_inApp removeFromSuperview];
        s_inApp = nil;
    });
}

extern "C" void MeheryShowInApp(const char* kind, const char* html, const char* align, const char* cross, const char* crossBg, const char* crossBorder, int draggable, int widthPct, int heightPct) {
    NSString* kindText = kind == NULL ? @"" : [NSString stringWithUTF8String:kind];
    NSString* htmlText = html == NULL ? @"" : [NSString stringWithUTF8String:html];
    NSString* alignText = align == NULL ? @"" : [NSString stringWithUTF8String:align];
    NSString* crossText = cross == NULL ? @"" : [NSString stringWithUTF8String:cross];
    NSString* crossBgText = crossBg == NULL ? @"" : [NSString stringWithUTF8String:crossBg];
    NSString* crossBorderText = crossBorder == NULL ? @"" : [NSString stringWithUTF8String:crossBorder];
    BOOL drag = draggable != 0;
    int wPct = widthPct;
    int hPct = heightPct;
    dispatch_async(dispatch_get_main_queue(), ^{
        UIView* gl = UnityGetGLView();
        if (gl == nil || htmlText.length == 0) {
            NSLog(@"[MeheryPush] in-app skipped host=%@ html=%lu", gl, (unsigned long)htmlText.length);
            return;
        }
        [s_inApp removeFromSuperview];
        MeheryInAppView* view = [[MeheryInAppView alloc] initWithHtml:htmlText kind:kindText align:alignText cross:crossText crossBg:crossBgText crossBorder:crossBorderText draggable:drag widthPct:wPct heightPct:hPct];
        MeheryPlaceOnScreen(view, gl);
        s_inApp = view;
        NSLog(@"[MeheryPush] in-app kind=%@ drag=%d size=%dx%d bounds=%@ orient=%d html=%lu", kindText, (int)drag, wPct, hPct, NSStringFromCGRect(view.bounds), (int)UnityCurrentOrientation(), (unsigned long)htmlText.length);
    });
}

extern "C" void MeheryRequestPushPermission(void) {
    MeheryInstallDelegate();
    MeheryRegisterDefaultCategories();
    NSString* pending = [[NSUserDefaults standardUserDefaults] stringForKey:@"mehery_pending_open"];
    if (pending.length > 0) {
        [[NSUserDefaults standardUserDefaults] removeObjectForKey:@"mehery_pending_open"];
        UnitySendMessage("MeheryPush", "OnNotificationOpen", pending.UTF8String);
    }
    UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
    [center requestAuthorizationWithOptions:(UNAuthorizationOptionAlert | UNAuthorizationOptionBadge | UNAuthorizationOptionSound)
                           completionHandler:^(BOOL granted, NSError* error) {
        dispatch_async(dispatch_get_main_queue(), ^{
            MeheryRegisterDefaultCategories();
            [[UIApplication sharedApplication] registerForRemoteNotifications];
        });
    }];
}
