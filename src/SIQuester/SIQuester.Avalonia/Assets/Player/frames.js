/*
 * Takes pictures from video files for the editor. Commands come from the local server as server-sent events, answers are sent back by POST requests.
 * The page works in the built-in web view and in any browser, also when its window is minimized or covered by other windows:
 * animation frames do not come then and timers are slow, so nothing important depends on them.
 */
(function (options) {
    'use strict';

    // The server refuses messages longer than 1 MB
    const maxPartLength = 700000;

    // Limits of waiting for a new frame, ms. Usually it comes together with the "seeked" event
    const frameWaiting = 400;
    const redrawDelay = 100;
    const maxRedraws = 4;

    // Two moments at this distance cannot belong to the same frame, seconds
    const farDistance = 1;

    // A short playing shows the frame rate
    const measuredFrames = 5;
    const measuring = 400;

    const jpegHeader = 'data:image/jpeg;base64,';
    const sampleWidth = 32;
    const sampleHeight = 18;

    const pageId = Math.random().toString(36).substring(2);
    const stage = document.getElementById('stage');
    const canvas = document.createElement('canvas');
    const context = canvas.getContext('2d', { alpha: true });
    const sample = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
    const players = new Map();

    sample.canvas.width = sampleWidth;
    sample.canvas.height = sampleHeight;

    function post(message) {
        return fetch(options.postUrl, { method: 'POST', body: JSON.stringify(message) });
    }

    function delay(time) {
        return new Promise(resolve => setTimeout(resolve, time));
    }

    class Player {
        constructor(url) {
            // Frames of one video are taken one after another
            this.queue = Promise.resolve();
            this.position = null;
            this.sample = null;
            this.missedFrames = 0;
            this.isConfirming = false; // Does the browser tell the time of frames

            const video = this.video = document.createElement('video');
            video.muted = true;
            video.playsInline = true;
            video.preload = 'auto';
            video.disableRemotePlayback = true;

            this.failure = new Promise((_, reject) => {
                this.fail = reject;
                video.addEventListener('error', () => {
                    if (video.error) {
                        reject(Object.assign(new Error(video.error.message || 'media error'), { code: video.error.code }));
                    }
                });
            });
            this.failure.catch(() => { });

            stage.append(video);
            video.src = url;
        }

        run(action) {
            const result = this.queue.then(action);
            this.queue = result.catch(() => { });
            return result;
        }

        waitFor(event) {
            return Promise.race([this.failure, new Promise(resolve => this.video.addEventListener(event, resolve, { once: true }))]);
        }

        async open() {
            const video = this.video;

            if (video.readyState < HTMLMediaElement.HAVE_CURRENT_DATA) {
                await this.waitFor('loadeddata');
            }

            if (!isFinite(video.duration)) {
                // Recorded videos do not contain their duration: it becomes known when the end is reached
                const sought = this.waitFor('seeked');
                video.currentTime = Number.MAX_SAFE_INTEGER;
                await sought;
            }

            if (!video.videoWidth) {
                throw Object.assign(new Error('no video track'), { code: 0 });
            }

            return {
                duration: isFinite(video.duration) ? video.duration : video.currentTime,
                width: video.videoWidth,
                height: video.videoHeight,
                frameRate: await this.warmUp()
            };
        }

        /*
         * Plays the beginning of the video without sound. It is required by engines themselves: a hidden page of Chromium does not load files
         * until something has been played in it, WebKit can show no picture before the first playing.
         * Besides, the frame rate becomes known.
         */
        async warmUp() {
            const video = this.video;
            const times = [];

            if (document.hidden) {
                return 0;
            }

            const measured = new Promise(resolve => {
                const watch = (_, frame) => {
                    times.push(frame.mediaTime);

                    if (times.length === measuredFrames) {
                        resolve();
                    } else {
                        video.requestVideoFrameCallback(watch);
                    }
                };

                if (video.requestVideoFrameCallback) {
                    video.requestVideoFrameCallback(watch);
                }
            });

            try {
                await Promise.race([Promise.all([video.play(), measured]), delay(measuring)]);
            } catch {
                // Playing is forbidden: frames can be taken without it
            }

            video.pause();

            // Some frames could be skipped, so the smallest interval is used
            const intervals = times.slice(1).map((time, index) => time - times[index]).filter(interval => interval > 0.001);
            return intervals.length > 0 ? 1 / Math.min(...intervals) : 0;
        }

        /*
         * Waits until the frame with the required time is shown and returns its exact time.
         * Returns null when the browser does not tell it: the page is hidden or the engine does not support it.
         * Must be called before the seek starts: the frame can be shown even before the "seeked" event.
         */
        async waitForFrame(time, sought) {
            const video = this.video;

            if (document.hidden || !video.requestVideoFrameCallback || this.missedFrames > 2) {
                await sought;
                return null;
            }

            let id = 0;

            const shown = new Promise(resolve => {
                const watch = (_, frame) => {
                    // A frame of the previous position can come first
                    if (frame.mediaTime <= time + 0.002 && time - frame.mediaTime < 1) {
                        resolve(frame.mediaTime);
                    } else {
                        id = video.requestVideoFrameCallback(watch);
                    }
                };

                id = video.requestVideoFrameCallback(watch);
            });

            await sought;
            const frameTime = await Promise.race([shown, delay(frameWaiting).then(() => null)]);
            video.cancelVideoFrameCallback(id);
            this.missedFrames = frameTime === null ? this.missedFrames + 1 : 0;
            return frameTime;
        }

        async capture(request) {
            const video = this.video;
            const time = Math.min(Math.max(0, request.time), Math.max(0, video.duration - 0.001));
            const isMoved = this.position === null || Math.abs(this.position - time) > 0.0005;
            let frameTime = isMoved ? null : this.frameTime;

            if (isMoved) {
                const shown = this.waitForFrame(time, this.waitFor('seeked'));
                const isFar = this.position !== null && Math.abs(this.position - time) > farDistance;
                video.currentTime = time;
                frameTime = await shown;
                const isChanged = await this.waitForPicture(frameTime !== null);
                this.position = time;

                // The end of the file is absent: the browser finishes the seek but goes on showing the old picture
                if (!isChanged && isFar && this.isConfirming && !document.hidden) {
                    throw Object.assign(new Error('no frame'), { code: 0 });
                }
            }

            this.frameTime = frameTime;
            this.isConfirming = this.isConfirming || frameTime !== null;

            const scale = Math.min(1, request.maxSize / Math.max(video.videoWidth, video.videoHeight));
            canvas.width = Math.max(1, Math.round(video.videoWidth * scale));
            canvas.height = Math.max(1, Math.round(video.videoHeight * scale));
            context.imageSmoothingQuality = 'high';
            context.drawImage(video, 0, 0, canvas.width, canvas.height);

            // The asynchronous version of this method waits for idle time, which never comes in a hidden page
            const url = canvas.toDataURL('image/jpeg', request.quality);

            if (!url.startsWith(jpegHeader)) {
                throw Object.assign(new Error('no picture'), { code: 0 });
            }

            return { time: frameTime === null ? video.currentTime : frameTime, width: canvas.width, height: canvas.height, data: url.substring(jpegHeader.length) };
        }

        /*
         * WebKit can report the end of a seek a little earlier than the new frame gets available. Then the canvas is empty or contains the old picture.
         * Returns false if the picture is still old.
         */
        async waitForPicture(isConfirmed) {
            for (let i = 0; i < maxRedraws; i++) {
                sample.clearRect(0, 0, sampleWidth, sampleHeight);
                sample.drawImage(this.video, 0, 0, sampleWidth, sampleHeight);

                const points = sample.getImageData(0, 0, sampleWidth, sampleHeight).data;
                const isEmpty = points[3] === 0;
                const isOld = !isConfirmed && this.sample !== null && points.every((point, index) => point === this.sample[index]);
                this.sample = points;

                if (!isEmpty && !isOld) {
                    return true;
                }

                await delay(redrawDelay);
            }

            return false;
        }

        close() {
            this.fail(new Error('closed'));
            this.video.removeAttribute('src');
            this.video.load(); // Closes the connection: a browser opens only a few of them at the same time
            this.video.remove();
        }
    }

    async function open(command) {
        close(command);
        const player = new Player(command.url);
        players.set(command.source, player);
        await post(Object.assign({ type: 'opened', request: command.request }, await player.run(() => player.open())));
    }

    async function capture(command) {
        const player = players.get(command.source);

        if (!player) {
            throw Object.assign(new Error('the video is not opened'), { code: 0 });
        }

        const picture = await player.run(() => player.capture(command));
        const count = Math.ceil(picture.data.length / maxPartLength);

        for (let part = 0; part < count; part++) {
            await post({
                type: 'frame',
                request: command.request,
                part: part,
                count: count,
                time: picture.time,
                width: picture.width,
                height: picture.height,
                data: picture.data.substring(part * maxPartLength, (part + 1) * maxPartLength)
            });
        }
    }

    function close(command) {
        const player = players.get(command.source);

        if (player) {
            players.delete(command.source);
            player.close();
        }
    }

    const commands = { open: open, capture: capture, close: close };

    async function execute(command) {
        if (command.page !== pageId) {
            return; // The command has been sent to a page which was opened here before
        }

        try {
            await commands[command.type](command);
        } catch (error) {
            await post({ type: 'failed', request: command.request, code: error.code || 0, message: String(error.message || error) });
        }
    }

    function reportState(type) {
        return post({ type: type, page: pageId, isHidden: document.hidden, userAgent: navigator.userAgent });
    }

    document.addEventListener('visibilitychange', () => reportState('visibility').catch(() => { }));

    // The small built-in view must not take the keyboard from the window
    window.addEventListener('pointerdown', () => {
        if (window.innerWidth < 300) {
            post({ type: 'activated' }).catch(() => { });
        }
    });

    // A dropped file would be opened instead of this page
    window.addEventListener('dragover', event => event.preventDefault());
    window.addEventListener('drop', event => event.preventDefault());

    function reportClosing() {
        navigator.sendBeacon(options.postUrl, JSON.stringify({ type: 'closed', page: pageId }));
    }

    window.addEventListener('pagehide', reportClosing);

    const source = new EventSource(options.eventsUrl);
    source.onopen = () => reportState('ready');
    source.onmessage = event => execute(JSON.parse(event.data)).catch(() => { });

    source.onerror = () => {
        // Usually the window has been closed in the editor. After a failure of the connection the editor opens the page again
        source.close();
        reportClosing();
        Array.from(players.keys()).forEach(id => close({ source: id }));
        document.getElementById('hint').textContent = options.closedHint;
    };
})(/*options*/);
