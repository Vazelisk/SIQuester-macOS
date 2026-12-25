/*
 * Connects the SIGame table page to the editor.
 * The page expects a WebView2 host (window.chrome.webview). Here messages come from the local server as server-sent events,
 * and answers are sent back by POST requests, so the page works both in the built-in view and in any browser.
 */
(function (options) {
    'use strict';

    var id = String(Math.random());
    var listeners = [];
    var hint = null;
    var isReloading = false;

    function post(message) {
        fetch(options.postUrl, { method: 'POST', body: JSON.stringify(message) }).catch(function () { });
    }

    function dispatch(message) {
        listeners.slice().forEach(function (listener) { listener({ data: message }); });
    }

    Object.defineProperty(window, 'chrome', {
        configurable: true,
        value: {
            webview: {
                addEventListener: function (type, listener) {
                    if (type === 'message') {
                        listeners.push(listener);
                    }
                },
                removeEventListener: function (type, listener) {
                    listeners = listeners.filter(function (item) { return item !== listener; });
                },
                postMessage: post
            }
        }
    });

    function showHint(text) {
        hideHint();
        hint = document.createElement('div');
        hint.textContent = text;
        hint.style.cssText = 'position:fixed;left:50%;bottom:28px;transform:translateX(-50%);z-index:1000;padding:12px 22px;border-radius:10px;'
            + 'background:rgba(0,0,0,.8);color:#fff;font:17px sans-serif;text-align:center;pointer-events:none';
        document.body.appendChild(hint);
    }

    function hideHint() {
        if (hint) {
            hint.remove();
            hint = null;
        }
    }

    // Audio and video: the editor needs their length to show the next step in time

    function reportOpened(kind, duration) {
        if (isFinite(duration)) {
            post({ type: 'mediaOpened', kind: kind, duration: duration });
        }
    }

    function reportFailed(kind, error) {
        post({ type: 'mediaFailed', kind: kind, message: String(error || '') });
    }

    var decodeAudioData = AudioContext.prototype.decodeAudioData;
    AudioContext.prototype.decodeAudioData = function () {
        var result = decodeAudioData.apply(this, arguments);
        result.then(
            function (buffer) { reportOpened('audio', buffer.duration); },
            function (error) { reportFailed('audio', error); });
        return result;
    };

    var startSource = AudioBufferSourceNode.prototype.start;
    AudioBufferSourceNode.prototype.start = function (when, offset) {
        var node = this;
        var startTime = node.context.currentTime;
        var length = node.buffer ? node.buffer.duration - (offset || 0) : 0;

        node.addEventListener('ended', function () {
            // The event is also raised when the sound is paused
            if (node.context.currentTime - startTime >= length - 0.1) {
                post({ type: 'mediaEnded', kind: 'audio' });
            }
        });

        return startSource.apply(node, arguments);
    };

    // Media events do not bubble but they can be captured
    document.addEventListener('loadedmetadata', function (e) { reportOpened('video', e.target.duration); }, true);
    document.addEventListener('ended', function () { post({ type: 'mediaEnded', kind: 'video' }); }, true);

    window.addEventListener('error', function (e) {
        var name = e.target && e.target.tagName;

        if (name === 'VIDEO' || name === 'SOURCE') {
            reportFailed('video');
        } else if (name === 'IMG') {
            reportFailed('image');
        } else if (e.message) {
            post({ type: 'error', message: e.message });
        }
    }, true);

    // Browsers do not play sound until the user touches the page

    function checkSound() {
        var context = new AudioContext();

        window.setTimeout(function () {
            if (context.state === 'running') {
                context.close();
                return;
            }

            showHint(options.soundHint);

            window.addEventListener('pointerdown', function () {
                hideHint();
                context.close();
                document.querySelectorAll('video').forEach(function (video) {
                    if (video.paused && video.autoplay) {
                        video.play();
                    }
                });
            }, { once: true });
        }, 700);
    }

    window.addEventListener('keydown', function (e) {
        if (e.key === ' ' || e.key.indexOf('Arrow') === 0) {
            e.preventDefault();
        }

        if (!e.repeat && !e.ctrlKey && !e.metaKey && !e.altKey) {
            post({ type: 'keyPressed', key: e.key, code: e.code });
        }
    });

    window.addEventListener('pagehide', function () {
        navigator.sendBeacon(options.postUrl, JSON.stringify({ type: 'closed', id: id }));
    });

    // The page subscribes to messages in its last deferred script

    document.addEventListener('DOMContentLoaded', function () {
        var source = new EventSource(options.eventsUrl);

        source.onopen = function () {
            hideHint();
            post({
                type: 'ready',
                version: options.version,
                id: id,
                width: window.innerWidth,
                height: window.innerHeight,
                userAgent: navigator.userAgent
            });

            if (options.hasSound) {
                checkSound();
                options.hasSound = false;
            }
        };

        source.onmessage = function (e) {
            var message = JSON.parse(e.data);

            if (message.type === 'reload') {
                // Another question
                isReloading = true;
                source.close();
                window.location.reload();
            } else {
                dispatch(message);
            }
        };

        source.onerror = function () {
            if (!isReloading) {
                // The preview has been closed in the editor
                dispatch({ type: 'endPressButtonByTimeout' });
                showHint(options.closedHint);
            }
        };
    });
})(/*options*/);
