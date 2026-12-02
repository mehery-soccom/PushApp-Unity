#import <UIKit/UIKit.h>
#import <UserNotifications/UserNotifications.h>
#import <UserNotificationsUI/UserNotificationsUI.h>

@interface NotificationViewController : UIViewController <UNNotificationContentExtension, UIScrollViewDelegate>
@end

@implementation NotificationViewController {
    UILabel* _titleLabel;
    UILabel* _bodyLabel;
    UIScrollView* _scroll;
    UIStackView* _stack;
    UIPageControl* _pages;
    NSMutableArray<UIImageView*>* _images;
    NSTimer* _timer;
    NSInteger _page;
    NSLayoutConstraint* _carouselHeight;
}

- (void)viewDidLoad {
    [super viewDidLoad];
    _images = [NSMutableArray array];
    self.view.backgroundColor = UIColor.clearColor;

    _titleLabel = [UILabel new];
    _titleLabel.font = [UIFont systemFontOfSize:17 weight:UIFontWeightBold];
    _titleLabel.numberOfLines = 2;
    _bodyLabel = [UILabel new];
    _bodyLabel.font = [UIFont systemFontOfSize:15 weight:UIFontWeightRegular];
    _bodyLabel.numberOfLines = 4;

    UIStackView* text = [[UIStackView alloc] initWithArrangedSubviews:@[_titleLabel, _bodyLabel]];
    text.axis = UILayoutConstraintAxisVertical;
    text.spacing = 2;
    text.translatesAutoresizingMaskIntoConstraints = NO;

    _scroll = [UIScrollView new];
    _scroll.pagingEnabled = YES;
    _scroll.showsHorizontalScrollIndicator = NO;
    _scroll.delegate = self;
    _scroll.clipsToBounds = YES;
    _scroll.translatesAutoresizingMaskIntoConstraints = NO;

    _stack = [UIStackView new];
    _stack.axis = UILayoutConstraintAxisHorizontal;
    _stack.translatesAutoresizingMaskIntoConstraints = NO;
    [_scroll addSubview:_stack];

    _pages = [UIPageControl new];
    _pages.currentPageIndicatorTintColor = UIColor.whiteColor;
    _pages.pageIndicatorTintColor = [UIColor colorWithWhite:1 alpha:0.5];
    _pages.hidesForSinglePage = YES;
    _pages.translatesAutoresizingMaskIntoConstraints = NO;
    [_pages addTarget:self action:@selector(pageChanged:) forControlEvents:UIControlEventValueChanged];

    [self.view addSubview:text];
    [self.view addSubview:_scroll];
    [self.view addSubview:_pages];
    _carouselHeight = [_scroll.heightAnchor constraintEqualToConstant:230];
    [NSLayoutConstraint activateConstraints:@[
        [text.topAnchor constraintEqualToAnchor:self.view.topAnchor constant:12],
        [text.leadingAnchor constraintEqualToAnchor:self.view.leadingAnchor constant:12],
        [text.trailingAnchor constraintEqualToAnchor:self.view.trailingAnchor constant:-12],
        [_scroll.topAnchor constraintEqualToAnchor:text.bottomAnchor constant:8],
        [_scroll.leadingAnchor constraintEqualToAnchor:self.view.leadingAnchor],
        [_scroll.trailingAnchor constraintEqualToAnchor:self.view.trailingAnchor],
        [_scroll.bottomAnchor constraintEqualToAnchor:self.view.bottomAnchor],
        _carouselHeight,
        [_stack.topAnchor constraintEqualToAnchor:_scroll.topAnchor],
        [_stack.bottomAnchor constraintEqualToAnchor:_scroll.bottomAnchor],
        [_stack.leadingAnchor constraintEqualToAnchor:_scroll.leadingAnchor],
        [_stack.trailingAnchor constraintEqualToAnchor:_scroll.trailingAnchor],
        [_stack.heightAnchor constraintEqualToAnchor:_scroll.heightAnchor],
        [_pages.bottomAnchor constraintEqualToAnchor:_scroll.bottomAnchor constant:-10],
        [_pages.centerXAnchor constraintEqualToAnchor:self.view.centerXAnchor],
    ]];
    self.preferredContentSize = CGSizeMake(0, 300);
}

- (void)dealloc {
    [_timer invalidate];
}

- (void)didReceiveNotification:(UNNotification*)notification {
    UNNotificationContent* content = notification.request.content;
    _titleLabel.text = content.title;
    _bodyLabel.text = content.body;
    _titleLabel.hidden = content.title.length == 0;
    _bodyLabel.hidden = content.body.length == 0;
    for (UIImageView* imageView in _images) {
        [imageView removeFromSuperview];
    }
    [_images removeAllObjects];
    [_timer invalidate];
    _timer = nil;
    _page = 0;

    NSArray<UNNotificationAttachment*>* attachments = [content.attachments sortedArrayUsingComparator:^NSComparisonResult(UNNotificationAttachment* a, UNNotificationAttachment* b) {
        return [a.identifier compare:b.identifier];
    }];
    for (UNNotificationAttachment* attachment in attachments) {
        if (![attachment.URL startAccessingSecurityScopedResource]) {
            continue;
        }
        UIImage* image = [UIImage imageWithContentsOfFile:attachment.URL.path];
        [attachment.URL stopAccessingSecurityScopedResource];
        if (image == nil) {
            continue;
        }
        UIImageView* imageView = [[UIImageView alloc] initWithImage:image];
        imageView.contentMode = UIViewContentModeScaleAspectFill;
        imageView.clipsToBounds = YES;
        imageView.translatesAutoresizingMaskIntoConstraints = NO;
        [_stack addArrangedSubview:imageView];
        [imageView.widthAnchor constraintEqualToAnchor:_scroll.widthAnchor].active = YES;
        [_images addObject:imageView];
    }
    _pages.numberOfPages = _images.count;
    _pages.currentPage = 0;
    [self.view layoutIfNeeded];
    if (_images.count > 1) {
        _timer = [NSTimer scheduledTimerWithTimeInterval:3 target:self selector:@selector(advance) userInfo:nil repeats:YES];
        [[NSRunLoop mainRunLoop] addTimer:_timer forMode:NSRunLoopCommonModes];
    }
}

- (void)advance {
    if (_images.count < 2 || _scroll.bounds.size.width <= 0) {
        return;
    }
    [self showPage:(_page + 1) % _images.count animated:YES];
}

- (void)pageChanged:(UIPageControl*)control {
    [self showPage:control.currentPage animated:YES];
    [_timer invalidate];
    if (_images.count > 1) {
        _timer = [NSTimer scheduledTimerWithTimeInterval:3 target:self selector:@selector(advance) userInfo:nil repeats:YES];
    }
}

- (void)showPage:(NSInteger)page animated:(BOOL)animated {
    if (page < 0 || page >= (NSInteger)_images.count) {
        return;
    }
    _page = page;
    _pages.currentPage = page;
    [_scroll setContentOffset:CGPointMake(_scroll.bounds.size.width * page, 0) animated:animated];
}

- (void)scrollViewDidScroll:(UIScrollView*)scrollView {
    CGFloat width = scrollView.bounds.size.width;
    if (width <= 0) {
        return;
    }
    NSInteger page = (NSInteger)((scrollView.contentOffset.x + width * 0.5) / width);
    if (page >= 0 && page < _pages.numberOfPages) {
        _page = page;
        _pages.currentPage = page;
    }
}

- (void)scrollViewWillBeginDragging:(UIScrollView*)scrollView {
    [_timer invalidate];
    _timer = nil;
}

- (void)scrollViewDidEndDecelerating:(UIScrollView*)scrollView {
    if (_images.count > 1 && _timer == nil) {
        _timer = [NSTimer scheduledTimerWithTimeInterval:3 target:self selector:@selector(advance) userInfo:nil repeats:YES];
    }
}

@end
