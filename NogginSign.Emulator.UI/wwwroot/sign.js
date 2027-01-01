// Off, red, green and amber, in the order that SignDisplay uses
const colors = ['#231f1f', '#ff2a1a', '#2fe04a', '#ffae1f'];

// The size of an LED, compared to the space it has
const ledSize = 0.76;

const sprites = new WeakMap();

export function draw(canvas, pixels, columns, rows) {
	// Whole pixels keep the LEDs the same shape. Drawing them at the screen's own size keeps them sharp,
	// but if that's tiny the gaps would take over, so draw them bigger and let the browser shrink them.
	const pitch = Math.max(5, Math.round(canvas.clientWidth * devicePixelRatio / columns));
	if (canvas.width !== columns * pitch || canvas.height !== rows * pitch) {
		canvas.width = columns * pitch;
		canvas.height = rows * pitch;
	}
	// Signs of different sizes can have the same size of canvas, so check the LEDs too
	if (sprites.get(canvas)?.[0].width !== pitch) {
		sprites.set(canvas, colors.map(color => createLed(pitch, color)));
	}

	const context = canvas.getContext('2d');
	const leds = sprites.get(canvas);
	context.clearRect(0, 0, canvas.width, canvas.height);
	for (let i = 0; i < pixels.length; i++) {
		context.drawImage(leds[pixels[i]], (i % columns) * pitch, Math.floor(i / columns) * pitch);
	}
}

function createLed(pitch, color) {
	const led = document.createElement('canvas');
	led.width = led.height = pitch;
	const context = led.getContext('2d');
	context.fillStyle = color;
	context.beginPath();
	context.arc(pitch / 2, pitch / 2, pitch * ledSize / 2, 0, 2 * Math.PI);
	context.fill();
	return led;
}
