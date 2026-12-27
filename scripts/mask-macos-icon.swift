import AppKit

// Usage: swift scripts/mask-macos-icon.swift <input.png> <output.png>
//
// Rescales a full-bleed square logo into the macOS Big Sur app icon template:
// a 1024x1024 transparent canvas with an 824x824 rounded-square icon shape
// centered on it (100pt margin per side, ~185pt corner radius). The Dock and
// other platforms that render icons unmasked then show the same rounded shape
// as system apps instead of a sharp-cornered tile.

let canvasSize = 1024
let margin: CGFloat = 100
let cornerRadius: CGFloat = 185.4

func fail(_ message: String) -> Never {
    FileHandle.standardError.write(Data("error: \(message)\n".utf8))
    exit(1)
}

let arguments = CommandLine.arguments
guard arguments.count == 3 else {
    fail("usage: swift scripts/mask-macos-icon.swift <input.png> <output.png>")
}
let inputPath = arguments[1]
let outputPath = arguments[2]

guard let sourceData = try? Data(contentsOf: URL(fileURLWithPath: inputPath)),
      let sourceRep = NSBitmapImageRep(data: sourceData),
      let sourceImage = sourceRep.cgImage
else {
    fail("could not read a PNG image from \(inputPath)")
}
guard sourceImage.width == sourceImage.height else {
    fail("input must be square: \(sourceImage.width)x\(sourceImage.height)")
}

let shapeRect = CGRect(
    x: margin,
    y: margin,
    width: CGFloat(canvasSize) - margin * 2,
    height: CGFloat(canvasSize) - margin * 2
)
let maskPath = CGPath(
    roundedRect: shapeRect,
    cornerWidth: cornerRadius,
    cornerHeight: cornerRadius,
    transform: nil
)

guard let colorSpace = CGColorSpace(name: CGColorSpace.sRGB),
      let context = CGContext(
          data: nil,
          width: canvasSize,
          height: canvasSize,
          bitsPerComponent: 8,
          bytesPerRow: 0,
          space: colorSpace,
          bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
      )
else {
    fail("could not create the output drawing context")
}

context.interpolationQuality = .high
context.saveGState()
context.addPath(maskPath)
context.clip()
context.draw(sourceImage, in: shapeRect)
context.restoreGState()

guard let maskedImage = context.makeImage() else {
    fail("could not rasterize the masked icon")
}
let outputRep = NSBitmapImageRep(cgImage: maskedImage)

guard let pngData = outputRep.representation(using: .png, properties: [:]),
      (try? pngData.write(to: URL(fileURLWithPath: outputPath))) != nil
else {
    fail("could not write the masked PNG to \(outputPath)")
}

print("wrote \(outputPath) (\(canvasSize)x\(canvasSize), icon shape \(Int(shapeRect.width))pt with \(cornerRadius)pt corners)")