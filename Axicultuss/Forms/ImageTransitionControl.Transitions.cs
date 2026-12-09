using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

// Painting one frame of a transition: each transition type's drawing, and the frame's work space.
internal partial class ImageTransitionControl
{
		/// <summary>Registers an object made for the frame being painted (see _frameObjects) and returns it.</summary>
		private T FrameObject<T>(T disposable) where T : IDisposable
		{
			_frameObjects.Add(disposable);
			return disposable;
		}

		/// <summary>
		/// Gets the work space (_workSpace) ready for this frame, cleared to transparent as a new bitmap is,
		/// and makes its Graphics (wsg, released when the frame ends, also when it throws; a new one each
		/// frame, so no transform or clip of the last frame is left on it). The bitmap is kept for the next
		/// frame and made again only when the size changes. UI thread only (paint).
		/// </summary>
		private void CreateFrameWorkSpace(int width, int height)
		{
			if (_workSpace == null || _workSpace.Width != width || _workSpace.Height != height)
			{
				Bitmap replaced = _workSpace;
				_workSpace = null;
				replaced?.Dispose();
				_workSpace = new Bitmap(width, height, WorkSpaceFormat);
			}
			wsg = FrameObject(Graphics.FromImage(_workSpace));
			wsg.Clear(Color.Transparent);
		}

		/// <summary>Disposes the objects of the frame just painted, newest first (a Graphics before its bitmap). Never throws.</summary>
		private void ReleaseFrameObjects()
		{
			for (int i = _frameObjects.Count - 1; i >= 0; i--)
			{
				try
				{
					_frameObjects[i].Dispose();
				}
				catch
				{
				}
			}
			_frameObjects.Clear();
		}

		private void PaintFrame(PaintEventArgs e)
		{
			// One progress value for the whole frame (see _framePercentage).
			lock (_transitionLock)
			{
				_framePercentage = _currentPercentage;
			}
			GraphicsPath graphicsPath = null;
			GraphicsPath graphicsPath2 = null;
			if (_framePercentage < 100f)
			{
				if (_activeTransitionType == TransitionTypes.None)
				{
					DrawNewImageOpaque(e);
				}
				else if (_activeTransitionType == TransitionTypes.Ascend)
				{
					// Reusing cached ImageAttributes
					// Reusing cached ColorMatrix
					float slideDistance = 0f;
					int offsetY = 0;
					float alpha = 0f;
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						DrawImageToOutput(e, _currentBackgroundPicture, base.ClientRectangle, new Rectangle(0, 0, _currentBackgroundPicture.Width, _currentBackgroundPicture.Height), null);
						alpha = 0.003921569f * (255f * (1f - _framePercentage / 60f));
						alpha = (_cachedColorMatrix.Matrix33 = ((alpha > 1f) ? 1f : ((alpha < 0f) ? 0f : alpha)));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						DrawImageToOutput(e, _currentTextImage, base.ClientRectangle, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes, PanelType.Current);
						alpha = 0.003921569f * (510f * _framePercentage / 100f);
						alpha = (_cachedColorMatrix.Matrix33 = ((alpha > 1f) ? 1f : ((alpha < 0f) ? 0f : alpha)));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						slideDistance = 0.15f * (float)_newCombinedImage.Height;
						offsetY = (int)(slideDistance * _framePercentage / 100f - slideDistance);
						DrawImageToOutput(e, _newTextImage, base.ClientRectangle, new Rectangle(0, offsetY, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes, PanelType.New);
					}
					else
					{
						Draw_CurrentImage(e);
						_cachedColorMatrix.Matrix33 = 0.003921569f * (255f * _framePercentage / 100f);
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						slideDistance = 0.15f * (float)_newCombinedImage.Height;
						offsetY = (int)(slideDistance * _framePercentage / 100f - slideDistance);
						DrawImageToOutput(e, _newCombinedImage, base.ClientRectangle, new Rectangle(0, offsetY, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes);
					}
				}
				else if (_activeTransitionType == TransitionTypes.Descend)
				{
					// Reusing cached ImageAttributes
					// Reusing cached ColorMatrix
					float slideDistance = 0f;
					int offsetY = 0;
					float alpha = 0f;
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						DrawImageToOutput(e, _currentBackgroundPicture, base.ClientRectangle, new Rectangle(0, 0, _currentBackgroundPicture.Width, _currentBackgroundPicture.Height), null);
						alpha = 0.003921569f * (255f * (1f - _framePercentage / 60f));
						alpha = (_cachedColorMatrix.Matrix33 = ((alpha > 1f) ? 1f : ((alpha < 0f) ? 0f : alpha)));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						DrawImageToOutput(e, _currentTextImage, base.ClientRectangle, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes, PanelType.Current);
						alpha = 0.003921569f * (510f * _framePercentage / 100f);
						alpha = (_cachedColorMatrix.Matrix33 = ((alpha > 1f) ? 1f : ((alpha < 0f) ? 0f : alpha)));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						slideDistance = 0.15f * (float)_newCombinedImage.Height;
						offsetY = (int)(slideDistance - slideDistance * _framePercentage / 100f);
						DrawImageToOutput(e, _newTextImage, base.ClientRectangle, new Rectangle(0, offsetY, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes, PanelType.New);
					}
					else
					{
						Draw_CurrentImage(e);
						_cachedColorMatrix.Matrix33 = 0.003921569f * (255f * _framePercentage / 100f);
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						slideDistance = 0.15f * (float)_newCombinedImage.Height;
						offsetY = (int)(slideDistance - slideDistance * _framePercentage / 100f);
						DrawImageToOutput(e, _newCombinedImage, base.ClientRectangle, new Rectangle(0, offsetY, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes);
					}
				}
				else if (_activeTransitionType == TransitionTypes.DoorsOpen)
				{
					CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
					try
					{
						int leftSrcX = 0;
						int leftSrcY = 0;
						int leftSrcWidth = Convert.ToInt32(_newBackgroundPicture.Width / 2);
						int leftSrcHeight = _newBackgroundPicture.Height;
						Rectangle leftDestRect = new(0, 0, Convert.ToInt32((float)(_newBackgroundPicture.Width / 2) - (float)_newBackgroundPicture.Width * _framePercentage / 200f), _newBackgroundPicture.Height);
						int rightSrcX = Convert.ToInt32(_newBackgroundPicture.Width / 2);
						int rightSrcY = 0;
						int rightSrcWidth = Convert.ToInt32(_newBackgroundPicture.Width / 2);
						int rightSrcHeight = _newBackgroundPicture.Height;
						Rectangle rightDestRect = new(Convert.ToInt32((float)(_newBackgroundPicture.Width / 2) + (float)_newBackgroundPicture.Width * _framePercentage / 200f), 0, Convert.ToInt32((float)(_newBackgroundPicture.Width / 2) - (float)_newBackgroundPicture.Width * _framePercentage / 200f), _newBackgroundPicture.Height);
						if (TransitBackPictureAction == BackPicturesTransition.None)
						{
							Draw_NewImage(e);
							wsg.DrawImage(_newBackgroundPicture, leftDestRect, leftDestRect.X, leftDestRect.Y, leftDestRect.Width, leftDestRect.Height, GraphicsUnit.Pixel);
							wsg.DrawImage(_newBackgroundPicture, rightDestRect, rightDestRect.X, rightDestRect.Y, rightDestRect.Width, rightDestRect.Height, GraphicsUnit.Pixel);
							wsg.DrawImage(_currentTextImage, leftDestRect, leftSrcX, leftSrcY, leftSrcWidth, leftSrcHeight, GraphicsUnit.Pixel);
							wsg.DrawImage(_currentTextImage, rightDestRect, rightSrcX, rightSrcY, rightSrcWidth, rightSrcHeight, GraphicsUnit.Pixel);
							DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.Current);
						}
						else
						{
							Draw_NewImage(e);
							wsg.DrawImage(_currentCombinedImage, leftDestRect, leftSrcX, leftSrcY, leftSrcWidth, leftSrcHeight, GraphicsUnit.Pixel);
							wsg.DrawImage(_currentCombinedImage, rightDestRect, rightSrcX, rightSrcY, rightSrcWidth, rightSrcHeight, GraphicsUnit.Pixel);
							DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
						}
					}
					finally
					{
						// The work space's Graphics is made for this frame only (the bitmap is kept).
						wsg.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.DoorsClose)
				{
					CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
					try
					{
						int leftSrcX = 0;
						int leftSrcY = 0;
						int leftSrcWidth = Convert.ToInt32(_newBackgroundPicture.Width / 2);
						int leftSrcHeight = _newBackgroundPicture.Height;
						Rectangle leftDestRect = new(0, 0, Convert.ToInt32((float)_newBackgroundPicture.Width * _framePercentage / 200f), _newBackgroundPicture.Height);
						int rightSrcX = Convert.ToInt32(_newBackgroundPicture.Width / 2);
						int rightSrcY = 0;
						int rightSrcWidth = Convert.ToInt32(_newBackgroundPicture.Width / 2);
						int rightSrcHeight = _newBackgroundPicture.Height;
						Rectangle rightDestRect = new(Convert.ToInt32((float)_newBackgroundPicture.Width - (float)_newBackgroundPicture.Width * _framePercentage / 200f), 0, Convert.ToInt32((float)_newBackgroundPicture.Width * _framePercentage / 200f), _newBackgroundPicture.Height);
						if (TransitBackPictureAction == BackPicturesTransition.None)
						{
							Draw_CurrentImage(e);
							wsg.DrawImage(_newBackgroundPicture, leftDestRect, leftDestRect.X, leftDestRect.Y, leftDestRect.Width, leftDestRect.Height, GraphicsUnit.Pixel);
							wsg.DrawImage(_newBackgroundPicture, rightDestRect, rightDestRect.X, rightDestRect.Y, rightDestRect.Width, rightDestRect.Height, GraphicsUnit.Pixel);
							wsg.DrawImage(_newTextImage, leftDestRect, leftSrcX, leftSrcY, leftSrcWidth, leftSrcHeight, GraphicsUnit.Pixel);
							wsg.DrawImage(_newTextImage, rightDestRect, rightSrcX, rightSrcY, rightSrcWidth, rightSrcHeight, GraphicsUnit.Pixel);
							DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
						}
						else
						{
							Draw_CurrentImage(e);
							wsg.DrawImage(_newCombinedImage, leftDestRect, leftSrcX, leftSrcY, leftSrcWidth, leftSrcHeight, GraphicsUnit.Pixel);
							wsg.DrawImage(_newCombinedImage, rightDestRect, rightSrcX, rightSrcY, rightSrcWidth, rightSrcHeight, GraphicsUnit.Pixel);
							DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
						}
					}
					finally
					{
						// The work space's Graphics is made for this frame only (the bitmap is kept).
						wsg.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.Blinds_H)
				{
					Draw_CurrentImage(e);
					for (int i = 0; i <= _nHDivs; i++)
					{
						DrawImageToOutput(SourceRectangle: new Rectangle(0, i * (_newCombinedImage.Height / _nHDivs), _newCombinedImage.Width, Convert.ToInt32((float)(_newCombinedImage.Height / _nHDivs) * _framePercentage / 100f)), DestinationRectangle: new Rectangle(0, i * (base.Height / _nHDivs), base.Width, Convert.ToInt32((float)(base.Height / _nHDivs) * _framePercentage / 100f)), e: e, InImage: _newCombinedImage, InImageAttributes: null);
					}
				}
				else if (_activeTransitionType == TransitionTypes.Blinds_V)
				{
					Draw_CurrentImage(e);
					for (int j = 0; j <= _nVDivs; j++)
					{
						DrawImageToOutput(SourceRectangle: new Rectangle(j * (_newCombinedImage.Width / _nVDivs), 0, Convert.ToInt32((float)(_newCombinedImage.Width / _nVDivs) * _framePercentage / 100f), _newCombinedImage.Height), DestinationRectangle: new Rectangle(j * (base.Width / _nVDivs), 0, Convert.ToInt32((float)(base.Width / _nVDivs) * _framePercentage / 100f), base.Height), e: e, InImage: _newCombinedImage, InImageAttributes: null);
					}
				}
				else if (_activeTransitionType == TransitionTypes.Rectangle)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					int halfWidth = Convert.ToInt32((float)base.Width * _framePercentage / 200f);
					int halfHeight = Convert.ToInt32((float)base.Height * _framePercentage / 200f);
					graphicsPath.AddRectangle(new Rectangle(Convert.ToInt32(base.Width / 2 - halfWidth), Convert.ToInt32(base.Height / 2 - halfHeight), Convert.ToInt32(2 * halfWidth), Convert.ToInt32(2 * halfHeight)));
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.RectangleIn)
				{
					// The current picture stays inside a rectangle that shrinks to the centre, the new one
					// shows around it. Drawn in the order of the other shape transitions (current picture
					// with alert and reference text first, then the new picture inside the clip), so the
					// alert and reference text drawn after this branch, inside the same clip, come out once.
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					// Measured from the edges inwards, so the first frame's rectangle is exactly the client
					// area (also for an odd width or height).
					int insetX = Convert.ToInt32((float)base.Width * _framePercentage / 200f);
					int insetY = Convert.ToInt32((float)base.Height * _framePercentage / 200f);
					graphicsPath.AddRectangle(new Rectangle(insetX, insetY, Math.Max(0, base.Width - 2 * insetX), Math.Max(0, base.Height - 2 * insetY)));
					e.Graphics.SetClip(base.ClientRectangle, CombineMode.Replace);
					e.Graphics.SetClip(graphicsPath, CombineMode.Exclude);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Checkerboard)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					int cellWidth = Convert.ToInt32((float)base.Width * _framePercentage / 100f) / _nHDivs;
					// At least 1 px: on a screen smaller than the divisions the steps were 0 and the loops never ended.
					int cellHeight = Math.Max(1, base.Height / _nVDivs);
					int stepX = Math.Max(1, base.Width / _nHDivs);
					int rowIndex = 0;
					for (int i = 0; i <= base.Height; i += cellHeight)
					{
						for (int j = 0; j <= base.Width; j += stepX)
						{
							Rectangle rect = new(j, i, cellWidth, cellHeight);
							if ((rowIndex & 1) == 1)
							{
								rect.Offset(base.Width / (2 * _nVDivs), 0);
							}
							graphicsPath.AddRectangle(rect);
							if (_framePercentage >= 50f && (rowIndex & 1) == 1 && j == 0)
							{
								rect.Offset(-(base.Width / _nHDivs), 0);
								graphicsPath.AddRectangle(rect);
							}
						}
						rowIndex++;
					}
					Region region = FrameObject(new Region(graphicsPath));
					e.Graphics.SetClip(region, CombineMode.Replace);
					Draw_NewImage(e);
					region.Dispose();
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Circle)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					int radius = Convert.ToInt32((float)base.Width * 1.414f * _framePercentage / 200f);
					graphicsPath.AddEllipse(Convert.ToInt32(base.Width / 2 - radius), Convert.ToInt32(base.Height / 2 - radius), Convert.ToInt32(2 * radius), Convert.ToInt32(2 * radius));
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Cross)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath2 = FrameObject(new GraphicsPath());
					int armHalfLength = Convert.ToInt32((float)base.Width * _framePercentage / 200f);
					int armHalfWidth = Convert.ToInt32((float)base.Height * _framePercentage / 40f);
					graphicsPath.AddRectangle(new Rectangle(Convert.ToInt32(base.Width / 2 - armHalfWidth), Convert.ToInt32(base.Height / 2 - armHalfLength), Convert.ToInt32(2 * armHalfWidth), Convert.ToInt32(2 * armHalfLength)));
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					graphicsPath.AddRectangle(new Rectangle(Convert.ToInt32(base.Width / 2 - armHalfLength), Convert.ToInt32(base.Height / 2 - armHalfWidth), Convert.ToInt32(2 * armHalfLength), Convert.ToInt32(2 * armHalfWidth)));
					e.Graphics.SetClip(graphicsPath, CombineMode.Union);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Diamond)
				{
					Draw_CurrentImage(e);
					int halfWidth = Convert.ToInt32((float)base.Width * _framePercentage / 100f);
					int halfHeight = Convert.ToInt32((float)base.Height * _framePercentage / 100f);
					int centerX = Convert.ToInt32(base.Width / 2);
					int centerY = Convert.ToInt32(base.Height / 2);
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddPolygon((ReadOnlySpan<Point>)[
						new(centerX, centerY - halfHeight),
						new(centerX - halfWidth, centerY),
						new(centerX, centerY + halfHeight),
						new(centerX + halfWidth, centerY)
					]);
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Fade)
				{
					Draw_CurrentImage(e);
					// Reusing cached ImageAttributes
					// Reusing cached ColorMatrix
					_cachedColorMatrix.Matrix33 = 0.003921569f * (255f * _framePercentage / 100f);
					_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
					DrawImageToOutput(e, _newCombinedImage, base.ClientRectangle, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes);
				}
				else if (_activeTransitionType == TransitionTypes.Flip_H)
				{
					BackPicturesTransition transitBackPictureAction = TransitBackPictureAction;
					if (transitBackPictureAction == BackPicturesTransition.BothBackgrounds)
					{
						DrawDefaultBackPattern(e);
						if (_framePercentage < 50f)
						{
							DrawImageToOutput(e, _currentCombinedImage, new Rectangle(0, Convert.ToInt32((float)base.Height * _framePercentage / 100f), base.ClientRectangle.Width, Convert.ToInt32((float)base.Height - (float)base.Height * _framePercentage / 50f)), new Rectangle(0, 0, _currentCombinedImage.Width, _currentCombinedImage.Height), null);
						}
						else
						{
							DrawImageToOutput(e, _newCombinedImage, new Rectangle(0, Convert.ToInt32((float)base.Height - (float)base.Height * _framePercentage / 100f), base.ClientRectangle.Width, Convert.ToInt32((float)base.Height * (_framePercentage - 50f) / 50f)), new Rectangle(0, 0, _currentCombinedImage.Width, _currentCombinedImage.Height), null);
						}
					}
					else
					{
						CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
						int srcX = 0;
						int srcY = 0;
						int srcWidth = _currentCombinedImage.Width;
						int srcHeight = _currentCombinedImage.Height;
						int destX = 0;
						int destY = 0;
						int destWidth = _currentCombinedImage.Width;
						int destHeight = 0;
						switch (TransitBackPictureAction)
						{
							case BackPicturesTransition.CurrentOnly:
								DrawBackPatternOnWorkSpace(ref wsg, BackgroundImage);
								if (_framePercentage < 50f)
								{
									destY = Convert.ToInt32((float)_currentCombinedImage.Height * _framePercentage / 100f);
									destHeight = Convert.ToInt32((float)_currentCombinedImage.Height - (float)_currentCombinedImage.Height * _framePercentage / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_currentCombinedImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
								}
								else
								{
									destY = Convert.ToInt32((float)_currentCombinedImage.Height - (float)_currentCombinedImage.Height * _framePercentage / 100f);
									destHeight = Convert.ToInt32((float)_currentCombinedImage.Height * (_framePercentage - 50f) / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_newTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									wsg.DrawImage(_newPanelImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
								}
								break;
							case BackPicturesTransition.NewOnly:
								DrawBackPatternOnWorkSpace(ref wsg, BackgroundImage);
								if (_framePercentage < 50f)
								{
									destY = Convert.ToInt32((float)_currentCombinedImage.Height * _framePercentage / 100f);
									destHeight = Convert.ToInt32((float)_currentCombinedImage.Height - (float)_currentCombinedImage.Height * _framePercentage / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_currentTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									wsg.DrawImage(_currentPanelImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
								}
								else
								{
									destY = Convert.ToInt32((float)_currentCombinedImage.Height - (float)_currentCombinedImage.Height * _framePercentage / 100f);
									destHeight = Convert.ToInt32((float)_currentCombinedImage.Height * (_framePercentage - 50f) / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_newCombinedImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
								}
								break;
							default:
								DrawBackPatternOnWorkSpace(ref wsg, CurrentBackgroundPicture);
								if (_framePercentage < 50f)
								{
									destY = Convert.ToInt32((float)_currentCombinedImage.Height * _framePercentage / 100f);
									destHeight = Convert.ToInt32((float)_currentCombinedImage.Height - (float)_currentCombinedImage.Height * _framePercentage / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_currentTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.Current);
								}
								else
								{
									destY = Convert.ToInt32((float)_currentCombinedImage.Height - (float)_currentCombinedImage.Height * _framePercentage / 100f);
									destHeight = Convert.ToInt32((float)_currentCombinedImage.Height * (_framePercentage - 50f) / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_newTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
								}
								break;
						}
						wsg.Dispose();
					}
					
				}
				else if (_activeTransitionType == TransitionTypes.Flip_V)
				{
					BackPicturesTransition transitBackPictureAction = TransitBackPictureAction;
					if (transitBackPictureAction == BackPicturesTransition.BothBackgrounds)
					{
						DrawDefaultBackPattern(e);
						if (_framePercentage < 50f)
						{
							DrawImageToOutput(e, _currentCombinedImage, new Rectangle(Convert.ToInt32((float)base.Width * _framePercentage / 100f), 0, Convert.ToInt32((float)base.Width - (float)base.Width * _framePercentage / 50f), base.ClientRectangle.Height), new Rectangle(0, 0, _currentCombinedImage.Width, _currentCombinedImage.Height), null);
						}
						else
						{
							DrawImageToOutput(e, _newCombinedImage, new Rectangle(Convert.ToInt32((float)base.Width - (float)base.Width * _framePercentage / 100f), 0, Convert.ToInt32((float)base.Width * (_framePercentage - 50f) / 50f), base.ClientRectangle.Height), new Rectangle(0, 0, _currentCombinedImage.Width, _currentCombinedImage.Height), null);
						}
					}
					else
					{
						CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
						int srcX = 0;
						int srcY = 0;
						int srcWidth = _currentCombinedImage.Width;
						int srcHeight = _currentCombinedImage.Height;
						int destX = 0;
						int destY = 0;
						int destWidth = 0;
						int destHeight = _currentCombinedImage.Height;
						switch (TransitBackPictureAction)
						{
							case BackPicturesTransition.CurrentOnly:
								DrawBackPatternOnWorkSpace(ref wsg, BackgroundImage);
								if (_framePercentage < 50f)
								{
									destX = Convert.ToInt32((float)_currentCombinedImage.Width * _framePercentage / 100f);
									destWidth = Convert.ToInt32((float)_currentCombinedImage.Width - (float)_currentCombinedImage.Width * _framePercentage / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_currentCombinedImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
								}
								else
								{
									destX = Convert.ToInt32((float)_currentCombinedImage.Width - (float)_currentCombinedImage.Width * _framePercentage / 100f);
									destWidth = Convert.ToInt32((float)_currentCombinedImage.Width * (_framePercentage - 50f) / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_newTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									wsg.DrawImage(_newPanelImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
								}
								break;
							case BackPicturesTransition.NewOnly:
								DrawBackPatternOnWorkSpace(ref wsg, BackgroundImage);
								if (_framePercentage < 50f)
								{
									destX = Convert.ToInt32((float)_currentCombinedImage.Width * _framePercentage / 100f);
									destWidth = Convert.ToInt32((float)_currentCombinedImage.Width - (float)_currentCombinedImage.Width * _framePercentage / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_currentTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.CurrentWithTrans);
								}
								else
								{
									destX = Convert.ToInt32((float)_currentCombinedImage.Width - (float)_currentCombinedImage.Width * _framePercentage / 100f);
									destWidth = Convert.ToInt32((float)_currentCombinedImage.Width * (_framePercentage - 50f) / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_newCombinedImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
								}
								break;
							default:
								DrawBackPatternOnWorkSpace(ref wsg, CurrentBackgroundPicture);
								if (_framePercentage < 50f)
								{
									destX = Convert.ToInt32((float)_currentCombinedImage.Width * _framePercentage / 100f);
									destWidth = Convert.ToInt32((float)_currentCombinedImage.Width - (float)_currentCombinedImage.Width * _framePercentage / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_currentTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.Current);
								}
								else
								{
									destX = Convert.ToInt32((float)_currentCombinedImage.Width - (float)_currentCombinedImage.Width * _framePercentage / 100f);
									destWidth = Convert.ToInt32((float)_currentCombinedImage.Width * (_framePercentage - 50f) / 50f);
									Rectangle destRect = new(destX, destY, destWidth, destHeight);
									wsg.DrawImage(_newTextImage, destRect, srcX, srcY, srcWidth, srcHeight, GraphicsUnit.Pixel);
									DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
								}
								break;
						}
						wsg.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.Gentle_Zoom)
				{
					float zoom = 0f;
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						zoom = 0.85f + 0.15f * _framePercentage / 100f;
						if (zoom < 0f)
						{
							zoom = 0.85f;
						}
						else if (zoom > 1f)
						{
							zoom = 1f;
						}
						Draw_CurrentImage(e);
						float dx = _newBackgroundPicture.Width / 2;
						float dy = _newBackgroundPicture.Height / 2;
						CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
						Rectangle destRect = new(-_newBackgroundPicture.Width / 2, -1 - _newBackgroundPicture.Height / 2, _newBackgroundPicture.Width, _newBackgroundPicture.Height);
						Rectangle rectangle = new(destRect.Width / 2 - (int)(zoom * (float)destRect.Width / 2f), destRect.Height / 2 - (int)(zoom * (float)destRect.Height / 2f), (int)(zoom * (float)destRect.Width), (int)(zoom * (float)destRect.Height));
						wsg.DrawImage(_newBackgroundPicture, rectangle, rectangle, GraphicsUnit.Pixel);
						Matrix matrix = FrameObject(new Matrix(zoom, 0f, 0f, zoom, dx, dy));
						wsg.Transform = matrix;
						wsg.DrawImage(_newTextImage, destRect, 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
						DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
						matrix.Dispose();
						wsg.Dispose();
					}
					else
					{
						zoom = 0.8f + 0.2f * _framePercentage / 100f;
						if (zoom < 0f)
						{
							zoom = 0.8f;
						}
						else if (zoom > 1f)
						{
							zoom = 1f;
						}
						// Reusing cached ImageAttributes
						// Reusing cached ColorMatrix
						float alpha = 0f;
						alpha = 0.003921569f * (255f * (1f - _framePercentage / 60f));
						alpha = (_cachedColorMatrix.Matrix33 = ((alpha > 1f) ? 1f : ((alpha < 0f) ? 0f : alpha)));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						DrawImageToOutput(e, _currentCombinedImage, base.ClientRectangle, new Rectangle(0, 0, _currentBackgroundPicture.Width, _currentBackgroundPicture.Height), _cachedImageAttributes);
						alpha = 0.003921569f * (510f * _framePercentage / 100f);
						alpha = (_cachedColorMatrix.Matrix33 = ((alpha > 1f) ? 1f : ((alpha < 0f) ? 0f : alpha)));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						float dx = base.Width / 2;
						float dy = base.Height / 2;
						Matrix matrix = FrameObject(new Matrix(zoom, 0f, 0f, zoom, dx, dy));
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _newCombinedImage, new Rectangle(-base.Width / 2, -1 - base.Height / 2, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes);
						matrix.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.Oval)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					int radiusX = Convert.ToInt32((float)base.Width * 1.414f * _framePercentage / 200f);
					int radiusY = Convert.ToInt32((float)base.Height * 1.2f * _framePercentage / 200f);
					graphicsPath.AddEllipse(Convert.ToInt32(base.Width / 2 - radiusX), Convert.ToInt32(base.Height / 2 - radiusY), Convert.ToInt32(2 * radiusX), Convert.ToInt32(2 * radiusY));
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Mesh)
				{
					Draw_CurrentImage(e);
					int columnCount = _nHDivs * 5;
					int rowCount = _nVDivs * 8;
					graphicsPath = FrameObject(new GraphicsPath());
					int cellWidth = Convert.ToInt32((float)base.Width * _framePercentage / 100f) / columnCount;
					// At least 1 px: on a screen under 64 px high (or 50 px wide) the steps were 0 and the loops never ended.
					int cellHeight = Math.Max(1, base.Height / rowCount);
					int stepX = Math.Max(1, base.Width / columnCount);
					int rowIndex = 0;
					for (int i = 0; i <= base.Height; i += cellHeight)
					{
						for (int j = 0; j <= base.Width; j += stepX)
						{
							Rectangle rect = new(j, i, cellWidth, cellHeight);
							if ((rowIndex & 1) == 1)
							{
								rect.Offset(base.Width / (2 * rowCount), 0);
							}
							graphicsPath.AddRectangle(rect);
							if (_framePercentage >= 50f && (rowIndex & 1) == 1 && j == 0)
							{
								rect.Offset(-(base.Width / columnCount), 0);
								graphicsPath.AddRectangle(rect);
							}
						}
						rowIndex++;
					}
					Region region = FrameObject(new Region(graphicsPath));
					e.Graphics.SetClip(region, CombineMode.Replace);
					Draw_NewImage(e);
					region.Dispose();
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.InLeft)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.InTop)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.InRight)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.InBottom)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.InTopLeft)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.InTopRight)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.InBottomLeft)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.InBottomRight)
				{
					Draw_TranSlideIn(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutLeft)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutTop)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutRight)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutBottom)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutTopLeft)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutTopRight)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutBottomLeft)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.OutBottomRight)
				{
					Draw_TranSlideOut(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.RevealLeftRight)
				{
					Draw_TranSlideReveal(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.RevealTopDown)
				{
					Draw_TranSlideReveal(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.RevealRightLeft)
				{
					Draw_TranSlideReveal(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.RevealDownUp)
				{
					Draw_TranSlideReveal(e, _activeTransitionType);
				}
				else if (_activeTransitionType == TransitionTypes.Scroll)
				{
					int offsetY = (int)((float)_newCombinedImage.Height * _framePercentage / 100f);
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						DrawImageToOutput(e, _currentBackgroundPicture, base.ClientRectangle, new Rectangle(0, 0, _currentBackgroundPicture.Width, _currentBackgroundPicture.Height), null);
						DrawImageToOutput(e, _currentTextImage, base.ClientRectangle, new Rectangle(0, offsetY, _currentBackgroundPicture.Width, _currentBackgroundPicture.Height), null, PanelType.Current);
						DrawImageToOutput(e, _newTextImage, base.ClientRectangle, new Rectangle(0, offsetY - _newCombinedImage.Height, _newCombinedImage.Width, _newCombinedImage.Height), null);
					}
					else
					{
						DrawImageToOutput(e, _currentCombinedImage, base.ClientRectangle, new Rectangle(0, offsetY, _currentBackgroundPicture.Width, _currentBackgroundPicture.Height), null);
						DrawImageToOutput(e, _newCombinedImage, base.ClientRectangle, new Rectangle(0, offsetY - _newCombinedImage.Height, _newCombinedImage.Width, _newCombinedImage.Height), null);
					}
				}
				else if (_activeTransitionType == TransitionTypes.Spin)
				{
					float angle = 360f * _framePercentage / 100f;
					float dx = base.Width / 2;
					float dy = base.Height / 2;
					float scale = 1f * _framePercentage / 100f;
					if (scale == 0f)
					{
						scale = 0.01f;
					}
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						DrawImageToOutput(e, _newBackgroundPicture, base.ClientRectangle, new Rectangle(0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height), null);
						// Reusing cached ImageAttributes
						// Reusing cached ColorMatrix
						_cachedColorMatrix.Matrix33 = 0.003921569f * (255f * (1f - _framePercentage / 100f));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						DrawImageToOutput(e, _currentTextImage, base.ClientRectangle, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes, PanelType.Current);
						DrawImageToOutput(e, _currentPanelImage, base.ClientRectangle, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null, PanelType.Current);
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy));
						matrix.Rotate(angle, MatrixOrder.Prepend);
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _newTextImage, new Rectangle(-base.Width / 2, -base.Height / 2, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						matrix.Dispose();
					}
					else
					{
						Draw_CurrentImage(e);
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy));
						matrix.Rotate(angle, MatrixOrder.Prepend);
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _newCombinedImage, new Rectangle(-base.Width / 2, -base.Height / 2, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						matrix.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.Spiral)
				{
					double angleStep = Math.PI / 100.0;
					double radiusStep = Math.Max(base.Width * 2 / 3, base.Height * 2 / 3) / 100;
					float centerX = (float)base.Width * 0.59f;
					float centerY = (float)base.Height * 0.1475f;
					double spiralPos = _framePercentage - 100f;
					double spiralEnd = _framePercentage;
					if (spiralPos < 0.0)
					{
						spiralPos = 0.0;
					}
					double spiralAngle = angleStep * spiralEnd;
					PointF position = new(Convert.ToSingle((double)centerX + spiralPos * radiusStep * Math.Cos(spiralAngle)), Convert.ToSingle((double)centerY + spiralPos * radiusStep * Math.Sin(spiralAngle)));
					spiralAngle = angleStep * spiralPos;
					while (spiralPos <= spiralEnd)
					{
						PointF nextPoint = new(Convert.ToSingle((double)centerX + spiralPos * radiusStep * Math.Cos(spiralAngle)), Convert.ToSingle((double)centerY + spiralPos * radiusStep * Math.Sin(spiralAngle)));
						position = nextPoint;
						spiralPos += 0.1;
						spiralAngle += angleStep / 10.0;
					}
					int destWidth = (int)(_framePercentage * (float)base.ClientRectangle.Width / 100f);
					int destHeight = (int)(_framePercentage * (float)base.ClientRectangle.Height / 100f);
					Rectangle destinationRect = new((int)position.X, (int)position.Y, destWidth, destHeight);
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						// Reusing cached ImageAttributes
						// Reusing cached ColorMatrix
						_cachedColorMatrix.Matrix33 = 0.003921569f * (255f * (1f - _framePercentage / 200f));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						DrawImageToOutput(e, _currentBackgroundPicture, base.ClientRectangle, new Rectangle(0, 0, _currentBackgroundPicture.Width, _currentBackgroundPicture.Height), null);
						DrawImageToOutput(e, _currentTextImage, base.ClientRectangle, new Rectangle(0, 0, _currentTextImage.Width, _currentTextImage.Height), _cachedImageAttributes, PanelType.Current);
						DrawImageToOutput(e, _currentPanelImage, base.ClientRectangle, new Rectangle(0, 0, _currentTextImage.Width, _currentTextImage.Height), null, PanelType.Current);
						DrawImageToOutput(e, _newTextImage, destinationRect, new Rectangle(0, 0, _newTextImage.Width, _newTextImage.Height), null, PanelType.NewWithTrans);
					}
					else
					{
						Draw_CurrentImage(e);
						DrawImageToOutput(e, _newCombinedImage, destinationRect, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
					}
				}
				else if (_activeTransitionType == TransitionTypes.Star)
				{
					Draw_CurrentImage(e);
					Span<PointF> starPoints = stackalloc PointF[11];
					float starSize = Convert.ToInt32((float)base.Width * _framePercentage / 130f);
					float centerX = Convert.ToInt32(base.Width / 2);
					float centerY = Convert.ToInt32(base.Height / 2);
					float angle = 0f;
					bool isInnerPoint = false;
					int pointIndex = 0;
					while ((double)angle <= Math.PI * 2.0)
					{
						float radius = starSize * 0.65f + starSize * (float)((!isInnerPoint) ? 1 : 0);
						starPoints[pointIndex] = new PointF(centerX + (float)Math.Cos((double)angle - Math.PI / 2.0) * radius, centerY + (float)Math.Sin((double)angle - Math.PI / 2.0) * radius);
						angle += (float)Math.PI / 5f;
						isInnerPoint = !isInnerPoint;
						pointIndex++;
					}
					starPoints[pointIndex] = starPoints[0];
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddPolygon(starPoints);
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Heart)
				{
					Draw_CurrentImage(e);
					int halfSize = Convert.ToInt32((float)base.Height * _framePercentage / 100f);
					int centerX = Convert.ToInt32(base.Width / 2);
					int centerY = Convert.ToInt32(base.Height * 3 / 5);
					int lobeSize = (int)Math.Sqrt(halfSize * halfSize * 2);
					int lobeOffset = (lobeSize - halfSize) / 2;
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddEllipse(new Rectangle(centerX - lobeSize + lobeOffset, centerY - lobeSize + lobeOffset, lobeSize, lobeSize));
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					graphicsPath.AddEllipse(new Rectangle(centerX - lobeOffset, centerY - lobeSize + lobeOffset, lobeSize, lobeSize));
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					graphicsPath.AddPolygon((ReadOnlySpan<Point>)[
						new(centerX, centerY - halfSize),
						new(centerX - halfSize, centerY),
						new(centerX, centerY + halfSize),
						new(centerX + halfSize, centerY)
					]);
					e.Graphics.SetClip(graphicsPath, CombineMode.Union);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Stretch_H)
				{
					Draw_CurrentImage(e);
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						int destX = Convert.ToInt32(((float)_newBackgroundPicture.Width - (float)_newBackgroundPicture.Width * _framePercentage / 100f) / 2f);
						int destY = 0;
						int destWidth = Convert.ToInt32((float)_newBackgroundPicture.Width * _framePercentage / 100f);
						int destHeight = _newBackgroundPicture.Height;
						Rectangle destRect = new(destX, destY, destWidth, destHeight);
						CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
						wsg.DrawImage(_newBackgroundPicture, destRect, destRect, GraphicsUnit.Pixel);
						wsg.DrawImage(_newTextImage, destRect, 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
						DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
						wsg.Dispose();
					}
					else
					{
						DrawImageToOutput(e, _newCombinedImage, new Rectangle(Convert.ToInt32(((float)base.Width - (float)base.Width * _framePercentage / 100f) / 2f), 0, Convert.ToInt32((float)base.Width * _framePercentage / 100f), base.ClientRectangle.Height), new Rectangle(0, 0, _currentCombinedImage.Width, _currentCombinedImage.Height), null);
					}
				}
				else if (_activeTransitionType == TransitionTypes.Stretch_V)
				{
					Draw_CurrentImage(e);
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						int destX = 0;
						int destY = Convert.ToInt32(((float)_newBackgroundPicture.Height - (float)_newBackgroundPicture.Height * _framePercentage / 100f) / 2f);
						int destWidth = _newBackgroundPicture.Width;
						int destHeight = Convert.ToInt32((float)_newBackgroundPicture.Height * _framePercentage / 100f);
						Rectangle destRect = new(destX, destY, destWidth, destHeight);
						
						CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
						wsg.DrawImage(_newBackgroundPicture, destRect, destRect, GraphicsUnit.Pixel);
						wsg.DrawImage(_newTextImage, destRect, 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
						DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
						wsg.Dispose();
					}
					else
					{
						DrawImageToOutput(e, _newCombinedImage, new Rectangle(0, Convert.ToInt32(((float)base.Height - (float)base.Height * _framePercentage / 100f) / 2f), base.ClientRectangle.Width, Convert.ToInt32((float)base.Height * _framePercentage / 100f)), new Rectangle(0, 0, _currentCombinedImage.Width, _currentCombinedImage.Height), null);
					}
				}
				else if (_activeTransitionType == TransitionTypes.Away)
				{
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						DrawImageToOutput(e, _newCombinedImage, base.ClientRectangle, new Rectangle(0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height), null);
						float dx = 0f;
						float dy = 0f;
						float scale = 1f;
						// Reusing cached ImageAttributes
						// Reusing cached ColorMatrix
						_cachedColorMatrix.Matrix33 = 0.003921569f * (255f * (1f - _framePercentage / 100f));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						dx = base.Width / 2;
						dy = base.Height;
						scale = 1f - 1f * _framePercentage / 100f;
						if (scale == 0f)
						{
							scale = 0.01f;
						}
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, (float)base.Height * (1f - scale)));
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _currentTextImage, new Rectangle(-base.Width / 2, 0, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes, PanelType.CurrentWithTrans);
						matrix.Dispose();
					}
					else
					{
						Draw_NewImage(e);
						float scale = 1f - 1f * _framePercentage / 100f;
						if (scale == 0f)
						{
							scale = 0.01f;
						}
						float dx = base.Width / 2;
						float dy = base.Height;
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy * (1f - scale)));
						e.Graphics.Transform = matrix;
						if (TransitBackPictureAction == BackPicturesTransition.NewOnly)
						{
							DrawImageToOutput(e, _currentTextImage, new Rectangle(-base.Width / 2, -1 - base.Height / 20, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null, PanelType.CurrentWithTrans);
						}
						else
						{
							DrawImageToOutput(e, _currentCombinedImage, new Rectangle(-base.Width / 2, -1 - base.Height / 20, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						}
						matrix.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.Zoom_Away)
				{
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						DrawImageToOutput(e, _newBackgroundPicture, base.ClientRectangle, new Rectangle(0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height), null);
						float dx = 0f;
						float dy = 0f;
						// Reusing cached ImageAttributes
						// Reusing cached ColorMatrix
						_cachedColorMatrix.Matrix33 = 0.003921569f * (255f * (1f - _framePercentage / 100f));
						_cachedImageAttributes.SetColorMatrix(_cachedColorMatrix);
						dx = base.Width / 2;
						dy = base.Height;
						float scale = 1f;
						scale = 1f - 1f * _framePercentage / 100f;
						if (scale == 0f)
						{
							scale = 0.01f;
						}
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, (float)base.Height * (1f - scale)));
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _currentTextImage, new Rectangle(-base.Width / 2, 0, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), _cachedImageAttributes, PanelType.Current);
						dx = base.Width / 2;
						dy = base.Height / 3;
						scale = 0.2f + 0.8f * _framePercentage / 100f;
						if (scale == 0f)
						{
							scale = 0.01f;
						}
						matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy));
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _newTextImage, new Rectangle(-base.Width / 2, -1 - base.Height / 3, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null, PanelType.New);
						matrix.Dispose();
					}
					else
					{
						DrawDefaultBackPattern(e);
						float dx = base.Width / 2;
						float dy = base.Height / 3;
						float scale = 0.2f + 0.8f * _framePercentage / 100f;
						if (scale == 0f)
						{
							scale = 0.01f;
						}
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy));
						e.Graphics.Transform = matrix;
						if (TransitBackPictureAction == BackPicturesTransition.CurrentOnly)
						{
							DrawImageToOutput(e, _newTextImage, new Rectangle(-base.Width / 2, -1 - base.Height / 3, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						}
						else
						{
							DrawImageToOutput(e, _newCombinedImage, new Rectangle(-base.Width / 2, -1 - base.Height / 3, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						}
						scale = 1f - 1f * _framePercentage / 100f;
						if (scale == 0f)
						{
							scale = 0.01f;
						}
						dx = base.Width / 2;
						dy = base.Height;
						matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy * (1f - scale)));
						e.Graphics.Transform = matrix;
						if (TransitBackPictureAction == BackPicturesTransition.NewOnly)
						{
							DrawImageToOutput(e, _currentTextImage, new Rectangle(-base.Width / 2, -1 - base.Height / 20, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null, PanelType.Current);
						}
						else
						{
							DrawImageToOutput(e, _currentCombinedImage, new Rectangle(-base.Width / 2, -1 - base.Height / 20, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						}
						matrix.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.CircularWipe)
				{
					Draw_CurrentImage(e);
					float angle = 360f * _framePercentage / 100f;
					float diameter = (float)base.Width * 1.414f;
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 180f, angle);
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Wedge)
				{
					Draw_CurrentImage(e);
					float angle = 360f * _framePercentage / 100f;
					float diameter = (float)base.Width * 1.414f;
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 270f - angle / 2f, angle);
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.BowTie)
				{
					Draw_CurrentImage(e);
					float angle = 180f * _framePercentage / 100f;
					float diameter = (float)base.Width * 1.414f;
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 270f - angle / 2f, angle);
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 90f - angle / 2f, angle);
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.FanUp)
				{
					Draw_CurrentImage(e);
					float angle = 150f * _framePercentage / 100f;
					float diameter = (float)base.Width * 1.7f * 1.414f;
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, (float)base.Height - diameter * 0.9f, diameter, diameter, 90f - angle / 2f, angle);
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.WindMill)
				{
					Draw_CurrentImage(e);
					float angle = 90f * _framePercentage / 100f;
					float diameter = (float)base.Width * 1.414f;
					graphicsPath = FrameObject(new GraphicsPath());
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 270f, angle);
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 0f, angle);
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 90f, angle);
					graphicsPath.AddPie(((float)base.Width - diameter) / 2f, ((float)base.Height - diameter) / 2f, diameter, diameter, 180f, angle);
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.RandomBars)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					// Using static _random field instead
					int barIndex = 0;
					int barCount = base.Height / 2 + 1;
					int barsToAdd = (int)((float)barCount * _framePercentage / 100f) - TotalBitsArraySet;
					// Bars 0..barCount-1 are drawn; the walk wrapped only past Height, adding bars that are never drawn,
					// and one bar fewer than due was added per frame (the reveal lagged and snapped at 100 %).
					for (int k = 0; k < barsToAdd; k++)
					{
						barIndex = _random.Next(barCount);
						// At most one full lap: ends even if the set already holds every bar (e.g. indices left
						// from another transition type after a failed draw).
						int steps = 0;
						while (BitsArraySet.Contains(barIndex) && steps++ < barCount)
						{
							barIndex++;
							if (barIndex >= barCount)
							{
								barIndex = 0;
							}
						}
						if (steps > barCount)
						{
							break;
						}
						BitsArraySet.Add(barIndex);
					}
					TotalBitsArraySet = 0;
					int barWidth = base.Width;
					for (int k = 0; k <= barCount; k++)
					{
						if (BitsArraySet.Contains(k))
						{
							TotalBitsArraySet++;
							graphicsPath.AddRectangle(new Rectangle(0, k * 2, barWidth, 2));
						}
					}
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Dissolve)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					// Using static _random field instead
					int cellIndex = 0;
					int cellsToAdd = (int)((float)DissolveTotal * _framePercentage / 100f) - TotalBitsArraySet;
					for (int k = 0; k < cellsToAdd; k++)
					{
						cellIndex = _random.Next(DissolveTotal);
						BitsArraySet.Add(cellIndex);
					}
					TotalBitsArraySet = 0;
					int cellRow = 0;
					int cellColumn = 0;
					for (int k = 0; k < DissolveTotal; k++)
					{
						if (BitsArraySet.Contains(k))
						{
							cellRow = k / DissolveCountX;
							cellColumn = k - cellRow * DissolveCountX; // column 0..DissolveCountX-1 (was shifted one cell left)
							TotalBitsArraySet++;
							graphicsPath.AddRectangle(new Rectangle(cellColumn * DissolveSize, cellRow * DissolveSize, DissolveSize, DissolveSize));
						}
					}
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Mosaic)
				{
					Draw_CurrentImage(e);
					graphicsPath = FrameObject(new GraphicsPath());
					// Using static _random field instead
					int cellIndex = 0;
					int cellsToAdd = (int)((float)DissolveTotal * _framePercentage / 100f) - TotalBitsArraySet;
					for (int k = 0; k < cellsToAdd; k++)
					{
						cellIndex = _random.Next(DissolveTotal);
						// At most one full lap (see RandomBars).
						int steps = 0;
						while (BitsArraySet.Contains(cellIndex) && steps++ < DissolveTotal)
						{
							cellIndex++;
							if (cellIndex >= DissolveTotal)
							{
								cellIndex = 0;
							}
						}
						if (steps > DissolveTotal)
						{
							break;
						}
						BitsArraySet.Add(cellIndex);
					}
					TotalBitsArraySet = 0;
					int cellRow = 0;
					int cellColumn = 0;
					for (int k = 0; k < DissolveTotal; k++)
					{
						if (BitsArraySet.Contains(k))
						{
							cellRow = k / DissolveCountX;
							cellColumn = k - cellRow * DissolveCountX; // column 0..DissolveCountX-1 (was shifted one cell left)
							TotalBitsArraySet++;
							graphicsPath.AddRectangle(new Rectangle(cellColumn * DissolveSize, cellRow * DissolveSize, DissolveSize, DissolveSize));
						}
					}
					e.Graphics.SetClip(graphicsPath, CombineMode.Replace);
					Draw_NewImage(e);
					graphicsPath.Dispose();
				}
				else if (_activeTransitionType == TransitionTypes.Zoom_In)
				{
					Draw_CurrentImage(e);
					float scale = 0.2f + 0.8f * _framePercentage / 100f;
					if (scale == 0f)
					{
						scale = 0.01f;
					}
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						scale = (_framePercentage + 20f) / 100f;
						if (scale == 0f)
						{
							scale = 0.01f;
						}
						else if (scale > 1f)
						{
							scale = 1f;
						}
						float dx = _newBackgroundPicture.Width / 2;
						float dy = _newBackgroundPicture.Height / 2;
						
						CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
						Rectangle destRect = new(-_newBackgroundPicture.Width / 2, -1 - _newBackgroundPicture.Height / 2, _newBackgroundPicture.Width, _newBackgroundPicture.Height);
						Rectangle rectangle = new(destRect.Width / 2 - (int)(scale * (float)destRect.Width / 2f), destRect.Height / 2 - (int)(scale * (float)destRect.Height / 2f), (int)(scale * (float)destRect.Width), (int)(scale * (float)destRect.Height));
						wsg.DrawImage(_newBackgroundPicture, rectangle, rectangle, GraphicsUnit.Pixel);
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy));
						wsg.Transform = matrix;
						wsg.DrawImage(_newTextImage, destRect, 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
						DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
						matrix.Dispose();
						wsg.Dispose();
					}
					else
					{
						float dx = base.Width / 2;
						float dy = base.Height / 2;
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy));
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _newCombinedImage, new Rectangle(-base.Width / 2, -1 - base.Height / 2, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						matrix.Dispose();
					}
				}
				else if (_activeTransitionType == TransitionTypes.Zoom_Out)
				{
					float scale = 2f - _framePercentage / 100f;
					if (scale == 0f)
					{
						scale = 0.01f;
					}
					if (TransitBackPictureAction == BackPicturesTransition.None)
					{
						DrawImageToOutput(e, _newBackgroundPicture, base.ClientRectangle, new Rectangle(0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height), null);
						float dx = base.Width / 2;
						float dy = base.Height / 2;
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy * scale));
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _newTextImage, new Rectangle(-base.Width / 2, -1 - base.Height / 2, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null, PanelType.New);
						matrix.Dispose();
					}
					else
					{
						float dx = base.Width / 2;
						float dy = base.Height / 2;
						Matrix matrix = FrameObject(new Matrix(scale, 0f, 0f, scale, dx, dy * scale));
						e.Graphics.Transform = matrix;
						DrawImageToOutput(e, _newCombinedImage, new Rectangle(-base.Width / 2, -1 - base.Height / 2, base.Width, base.Height), new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
						matrix.Dispose();
					}
				}
				if (_alert.OverallPercentage < 100f)
				{
					AddAlertTextToImage(e);
				}
				if (_reference.OverallPercentage < 100f)
				{
					AddRefTextToImage(e);
				}
			}
			else
			{
				t?.Dispose();
				t = null;
				if (ItemFirstShowing)
				{
					RefGo();
					ItemFirstShowing = false;
				}
				// The transition is over: give back the work-space bitmap (picture size, ~8 MB at 1080p, ~33 MB at
				// 4K) until the next one needs it. Its Graphics belonged to an earlier frame and is already disposed.
				_workSpace?.Dispose();
				_workSpace = null;
				if (_alert.Running || _reference.Running)
				{
					_alert.EndIfComplete();
					_reference.EndIfComplete();
				}
				ReLoadNewImage(e);
				AddAlertTextToImage(e);
				AddRefTextToImage(e);
			}
		}

		private void ReLoadNewImage(PaintEventArgs e)
		{
			DrawNewImageOpaque(e);
		}

		/// <summary>
		/// Draws the new combined image over the whole screen, replacing what was there: on black, as the
		/// memory-DC copy this replaces did (its bitmap started black and was copied over the screen), so a
		/// picture with transparent parts or scaled edges comes out the same. Straight into the paint's
		/// Graphics: no screen-size bitmap or memory DC per paint.
		/// </summary>
		private void DrawNewImageOpaque(PaintEventArgs e)
		{
			Rectangle client = base.ClientRectangle;
			e.Graphics.FillRectangle(Brushes.Black, client);
			e.Graphics.DrawImage(_newCombinedImage, client, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), GraphicsUnit.Pixel);
		}

		private void Draw_CurrentImage(PaintEventArgs e)
		{
			if (_framePercentage < 100f)
			{
				DrawImageToOutput(e, _currentCombinedImage, base.ClientRectangle, new Rectangle(0, 0, _currentCombinedImage.Width, _currentCombinedImage.Height), null);
			}
			AddAlertTextToImage(e);
			AddRefTextToImage(e);
		}

		private void Draw_NewImage(PaintEventArgs e)
		{
			DrawImageToOutput(e, _newCombinedImage, base.ClientRectangle, new Rectangle(0, 0, _newCombinedImage.Width, _newCombinedImage.Height), null);
		}

		/// <summary>
		/// Draws (part of) a picture into this paint's Graphics, with the current or new panel layer over it
		/// when <paramref name="InPanelType"/> says so (the panel scaled like the picture, or taken from the same
		/// source rectangle for the ...WithTrans types), and with <paramref name="InImageAttributes"/> (fades)
		/// on both when given.
		/// </summary>
		private void DrawImageToOutput(PaintEventArgs e, Image InImage, Rectangle DestinationRectangle, Rectangle SourceRectangle, ImageAttributes InImageAttributes, PanelType InPanelType = PanelType.NoAction)
		{
			if (InImageAttributes == null)
			{
				e.Graphics.DrawImage(InImage, DestinationRectangle, SourceRectangle, GraphicsUnit.Pixel);
				switch (InPanelType)
				{
				case PanelType.Current:
					e.Graphics.DrawImage(CurrentPanelImage, DestinationRectangle, new Rectangle(0, 0, SourceRectangle.Width, SourceRectangle.Height), GraphicsUnit.Pixel);
					break;
				case PanelType.CurrentWithTrans:
					e.Graphics.DrawImage(CurrentPanelImage, DestinationRectangle, SourceRectangle, GraphicsUnit.Pixel);
					break;
				case PanelType.New:
					e.Graphics.DrawImage(NewPanelImage, DestinationRectangle, new Rectangle(0, 0, SourceRectangle.Width, SourceRectangle.Height), GraphicsUnit.Pixel);
					break;
				case PanelType.NewWithTrans:
					e.Graphics.DrawImage(NewPanelImage, DestinationRectangle, SourceRectangle, GraphicsUnit.Pixel);
					break;
				}
			}
			else
			{
				e.Graphics.DrawImage(InImage, DestinationRectangle, SourceRectangle.Left, SourceRectangle.Top, SourceRectangle.Width, SourceRectangle.Height, GraphicsUnit.Pixel, InImageAttributes);
				switch (InPanelType)
				{
				case PanelType.Current:
					e.Graphics.DrawImage(CurrentPanelImage, DestinationRectangle, 0, 0, SourceRectangle.Width, SourceRectangle.Height, GraphicsUnit.Pixel, InImageAttributes);
					break;
				case PanelType.CurrentWithTrans:
					e.Graphics.DrawImage(CurrentPanelImage, DestinationRectangle, SourceRectangle.Left, SourceRectangle.Top, SourceRectangle.Width, SourceRectangle.Height, GraphicsUnit.Pixel, InImageAttributes);
					break;
				case PanelType.New:
					e.Graphics.DrawImage(NewPanelImage, DestinationRectangle, 0, 0, SourceRectangle.Width, SourceRectangle.Height, GraphicsUnit.Pixel, InImageAttributes);
					break;
				case PanelType.NewWithTrans:
					e.Graphics.DrawImage(NewPanelImage, DestinationRectangle, SourceRectangle.Left, SourceRectangle.Top, SourceRectangle.Width, SourceRectangle.Height, GraphicsUnit.Pixel, InImageAttributes);
					break;
				}
			}
		}

		private void Draw_TranSlideIn(PaintEventArgs e, TransitionTypes InTransType)
		{
			float offsetY = 0f;
			float offsetX = 0f;
			// Replaced by every case below; only an unknown type would keep it (its 1 px shift down is as it was).
			Matrix transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, 0f, 1f));
			switch (InTransType)
			{
			case TransitionTypes.InLeft:
				offsetX = (float)_newBackgroundPicture.Width * _framePercentage / 100f - (float)_newBackgroundPicture.Width;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, 0f));
				break;
			case TransitionTypes.InTop:
				offsetY = (float)_newBackgroundPicture.Height * _framePercentage / 100f - (float)_newBackgroundPicture.Height;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, 0f, offsetY));
				break;
			case TransitionTypes.InRight:
				offsetX = (float)_newBackgroundPicture.Width - (float)_newBackgroundPicture.Width * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, 0f));
				break;
			case TransitionTypes.InBottom:
				offsetY = (float)_newBackgroundPicture.Height - (float)_newBackgroundPicture.Height * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, 0f, offsetY));
				break;
			case TransitionTypes.InTopLeft:
				offsetY = (float)_newBackgroundPicture.Height * _framePercentage / 100f - (float)_newBackgroundPicture.Height;
				offsetX = (float)_newBackgroundPicture.Width * _framePercentage / 100f - (float)_newBackgroundPicture.Width;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			case TransitionTypes.InTopRight:
				offsetY = (float)_newBackgroundPicture.Height * _framePercentage / 100f - (float)_newBackgroundPicture.Height;
				offsetX = (float)_newBackgroundPicture.Width - (float)_newBackgroundPicture.Width * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			case TransitionTypes.InBottomLeft:
				offsetY = (float)_newBackgroundPicture.Height - (float)_newBackgroundPicture.Height * _framePercentage / 100f;
				offsetX = (float)_newBackgroundPicture.Width * _framePercentage / 100f - (float)_newBackgroundPicture.Width;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			case TransitionTypes.InBottomRight:
				offsetY = (float)_newBackgroundPicture.Height - (float)_newBackgroundPicture.Height * _framePercentage / 100f;
				offsetX = (float)_newBackgroundPicture.Width - (float)_newBackgroundPicture.Width * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			}
			if (TransitBackPictureAction == BackPicturesTransition.None)
			{
				int x = (offsetX >= 0f) ? ((int)offsetX) : 0;
				int y = (offsetY >= 0f) ? ((int)offsetY) : 0;
				int width = (offsetX >= 0f) ? (_newBackgroundPicture.Width - (int)offsetX) : (_newBackgroundPicture.Width + (int)offsetX);
				int height = (offsetY >= 0f) ? (_newBackgroundPicture.Height - (int)offsetY) : (_newBackgroundPicture.Height + (int)offsetY);
				Rectangle rectangle = new(x, y, width, height);
				// Only this branch uses the work space (it was made, and cleared, in the other one too).
				CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
				wsg.DrawImage(_currentCombinedImage, new Rectangle(0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height), 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
				wsg.DrawImage(_newBackgroundPicture, rectangle, rectangle, GraphicsUnit.Pixel);
				wsg.DrawImage(_newTextImage, new Rectangle((int)offsetX, (int)offsetY, _newBackgroundPicture.Width, _newBackgroundPicture.Height), 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
				DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.New);
				wsg.Dispose();
			}
			else
			{
				Draw_CurrentImage(e);
				e.Graphics.Transform = transform;
				Draw_NewImage(e);
			}
		}

		private void Draw_TranSlideOut(PaintEventArgs e, TransitionTypes InTransType)
		{
			float offsetY = 0f;
			float offsetX = 0f;
			// Replaced by every case below; only an unknown type would keep it (its 1 px shift down is as it was).
			Matrix transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, 0f, 1f));
			switch (InTransType)
			{
			case TransitionTypes.OutLeft:
				offsetX = (float)(-_newBackgroundPicture.Width) * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, 0f));
				break;
			case TransitionTypes.OutTop:
				offsetY = (float)(-_newBackgroundPicture.Height) * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, 0f, offsetY));
				break;
			case TransitionTypes.OutRight:
				offsetX = (float)_newBackgroundPicture.Width * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, 0f));
				break;
			case TransitionTypes.OutBottom:
				offsetY = (float)_newBackgroundPicture.Height * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, 0f, offsetY));
				break;
			case TransitionTypes.OutTopLeft:
				offsetY = (float)(-_newBackgroundPicture.Height) * _framePercentage / 100f;
				offsetX = (float)(-_newBackgroundPicture.Width) * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			case TransitionTypes.OutTopRight:
				offsetY = (float)(-_newBackgroundPicture.Height) * _framePercentage / 100f;
				offsetX = (float)_newBackgroundPicture.Width * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			case TransitionTypes.OutBottomLeft:
				offsetY = (float)_newBackgroundPicture.Height * _framePercentage / 100f;
				offsetX = (float)(-_newBackgroundPicture.Width) * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			case TransitionTypes.OutBottomRight:
				offsetY = (float)_newBackgroundPicture.Height * _framePercentage / 100f;
				offsetX = (float)_newBackgroundPicture.Width * _framePercentage / 100f;
				transform = FrameObject(new Matrix(1f, 0f, 0f, 1f, offsetX, offsetY));
				break;
			}
			if (TransitBackPictureAction == BackPicturesTransition.None)
			{
				int x = (offsetX >= 0f) ? ((int)offsetX) : 0;
				int y = (offsetY >= 0f) ? ((int)offsetY) : 0;
				int width = (offsetX >= 0f) ? (_newBackgroundPicture.Width - (int)offsetX) : (_newBackgroundPicture.Width + (int)offsetX);
				int height = (offsetY >= 0f) ? (_newBackgroundPicture.Height - (int)offsetY) : (_newBackgroundPicture.Height + (int)offsetY);
				Rectangle rectangle = new(x, y, width, height);
				// Only this branch uses the work space (it was made, and cleared, in the other one too).
				CreateFrameWorkSpace(_newBackgroundPicture.Width, _newBackgroundPicture.Height);
				wsg.DrawImage(NewCombinedImage, new Rectangle(0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height), 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
				wsg.DrawImage(_newBackgroundPicture, rectangle, rectangle, GraphicsUnit.Pixel);
				wsg.DrawImage(_currentTextImage, new Rectangle((int)offsetX, (int)offsetY, _newBackgroundPicture.Width, _newBackgroundPicture.Height), 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
				DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null, PanelType.Current);
				wsg.Dispose();
			}
			else
			{
				Draw_NewImage(e);
				e.Graphics.Transform = transform;
				Draw_CurrentImage(e);
			}
		}

		private void Draw_TranSlideReveal(PaintEventArgs e, TransitionTypes InTransType)
		{
			CreateFrameWorkSpace(NewCombinedImage.Width, NewCombinedImage.Height);
			wsg.DrawImage(NewCombinedImage, new Rectangle(0, 0, NewCombinedImage.Width, NewCombinedImage.Height), 0, 0, NewCombinedImage.Width, NewCombinedImage.Height, GraphicsUnit.Pixel);
			int visibleX = 0;
			int visibleY = 0;
			int width = NewCombinedImage.Width;
			int height = NewCombinedImage.Height;
			float progress = 1f * _framePercentage / 100f;
			switch (InTransType)
			{
			case TransitionTypes.RevealLeftRight:
				visibleX = (int)((float)_currentCombinedImage.Width * progress);
				width = _currentCombinedImage.Width - visibleX;
				break;
			case TransitionTypes.RevealTopDown:
				visibleY = (int)((float)_currentCombinedImage.Height * progress);
				height = _currentCombinedImage.Height - visibleY;
				break;
			case TransitionTypes.RevealRightLeft:
				width = (int)((float)_currentCombinedImage.Width * (1f - progress));
				break;
			case TransitionTypes.RevealDownUp:
				height = (int)((float)_currentCombinedImage.Height * (1f - progress));
				break;
			}
			Rectangle rectangle = new(visibleX, visibleY, width, height);
			wsg.DrawImage(_currentCombinedImage, rectangle, rectangle, GraphicsUnit.Pixel);
			DrawImageToOutput(e, _workSpace, base.ClientRectangle, new Rectangle(0, 0, _workSpace.Width, _workSpace.Height), null);
			wsg.Dispose();
		}
}
