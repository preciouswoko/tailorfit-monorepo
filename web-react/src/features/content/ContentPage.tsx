import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  createOnboardingSlide,
  createPopupCampaign,
  deleteOnboardingSlide,
  deletePopupCampaign,
  fetchOnboardingSlides,
  fetchPopupCampaigns,
  requestOnboardingUploadUrl,
  requestPopupUploadUrl,
  updateOnboardingSlide,
  updatePopupCampaign,
  uploadImageToPresignedUrl,
  type OnboardingSlideItem,
  type PopupAudience,
  type PopupCampaignItem,
} from '../../shared/api/content';

type ContentTab = 'onboarding' | 'popups';

const AUDIENCES: Array<{ value: PopupAudience; label: string }> = [
  { value: 'All', label: 'All users (Customers, Tailors & Riders)' },
  { value: 'Customer', label: 'Customers only' },
  { value: 'Tailor', label: 'Tailors only' },
  { value: 'Rider', label: 'Riders only' },
  { value: 'SpecificUsers', label: 'Specific user IDs' },
];

const QUICK_CTA_ROUTES: Array<{ label: string; route: string }> = [
  { label: 'None', route: '' },
  { label: 'Drop a custom design', route: '/customer/custom-requests/new' },
  { label: 'Find a tailor', route: '/customer/find-tailor' },
  { label: 'TailorFit Premium', route: '/customer/premium' },
  { label: 'Tailor custom requests', route: '/tailor/custom-requests' },
];

const ALLOWED_TYPES = ['image/jpeg', 'image/png', 'image/webp'];

function toLocalInputValue(iso: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function fromLocalInputValue(raw: string): string | null {
  const trimmed = raw.trim();
  if (!trimmed) return null;
  const d = new Date(trimmed);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

function formatAudience(audience: PopupAudience, userCount: number): string {
  switch (audience) {
    case 'All':
      return 'All users';
    case 'Customer':
      return 'Customers';
    case 'Tailor':
      return 'Tailors';
    case 'Rider':
      return 'Riders';
    case 'SpecificUsers':
      return `${userCount} specific user${userCount === 1 ? '' : 's'}`;
  }
}

export function ContentPage() {
  const [tab, setTab] = useState<ContentTab>('onboarding');

  return (
    <div className="tf-stack">
      <div className="tf-tabs" role="tablist" aria-label="App content sections">
        <button
          type="button"
          role="tab"
          aria-selected={tab === 'onboarding'}
          className={`tf-tab ${tab === 'onboarding' ? 'is-active' : ''}`}
          onClick={() => setTab('onboarding')}
        >
          Onboarding Slides
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={tab === 'popups'}
          className={`tf-tab ${tab === 'popups' ? 'is-active' : ''}`}
          onClick={() => setTab('popups')}
        >
          In-App Popups
        </button>
      </div>

      {tab === 'onboarding' ? <OnboardingSlidesManager /> : <PopupCampaignsManager />}
    </div>
  );
}

function OnboardingSlidesManager() {
  const [slides, setSlides] = useState<OnboardingSlideItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [editingId, setEditingId] = useState<string | null>(null);
  const [imageObjectKey, setImageObjectKey] = useState('');
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [badge, setBadge] = useState('');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [sortOrder, setSortOrder] = useState(0);
  const [isActive, setIsActive] = useState(true);
  const [uploading, setUploading] = useState(false);
  const [saving, setSaving] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const list = await fetchOnboardingSlides();
      setSlides(list);
      if (!editingId) {
        const nextOrder = list.length === 0 ? 0 : Math.max(...list.map((s) => s.sortOrder)) + 10;
        setSortOrder(nextOrder);
      }
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not load onboarding slides.');
    } finally {
      setLoading(false);
    }
  }, [editingId]);

  useEffect(() => {
    void load();
  }, [load]);

  const resetForm = () => {
    setEditingId(null);
    setImageObjectKey('');
    setPreviewUrl(null);
    setBadge('');
    setTitle('');
    setDescription('');
    setSortOrder(slides.length === 0 ? 0 : Math.max(...slides.map((s) => s.sortOrder)) + 10);
    setIsActive(true);
  };

  const handleFileChange = async (file: File | undefined) => {
    if (!file) return;
    if (!ALLOWED_TYPES.includes(file.type)) {
      setError('Upload a JPEG, PNG, or WebP image.');
      return;
    }
    setUploading(true);
    setError(null);
    try {
      const slot = await requestOnboardingUploadUrl(file.type);
      await uploadImageToPresignedUrl(slot.uploadUrl, file);
      setImageObjectKey(slot.objectKey);
      setPreviewUrl(URL.createObjectURL(file));
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Image upload failed.');
    } finally {
      setUploading(false);
    }
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!imageObjectKey) {
      setError('Upload a slide image before saving.');
      return;
    }
    setSaving(true);
    setError(null);
    setNotice(null);
    try {
      const payload = {
        imageObjectKey,
        badge: badge.trim() || null,
        title: title.trim() || null,
        description: description.trim() || null,
        sortOrder: Number.isFinite(sortOrder) ? sortOrder : 0,
        isActive,
      };
      if (editingId) {
        await updateOnboardingSlide(editingId, payload);
        setNotice('Onboarding slide updated.');
      } else {
        await createOnboardingSlide(payload);
        setNotice('Onboarding slide added to the app.');
      }
      resetForm();
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save onboarding slide.');
    } finally {
      setSaving(false);
    }
  };

  const startEdit = (slide: OnboardingSlideItem) => {
    setEditingId(slide.slideId);
    setImageObjectKey(slide.imageObjectKey ?? '');
    setPreviewUrl(slide.imageUrl);
    setBadge(slide.badge ?? '');
    setTitle(slide.title ?? '');
    setDescription(slide.description ?? '');
    setSortOrder(slide.sortOrder);
    setIsActive(slide.isActive);
    setNotice(null);
    setError(null);
  };

  const moveSlide = async (index: number, direction: -1 | 1) => {
    const target = index + direction;
    if (target < 0 || target >= slides.length) return;
    const current = slides[index];
    const other = slides[target];
    if (!current.imageObjectKey || !other.imageObjectKey) return;
    setError(null);
    try {
      const newOrderA = other.sortOrder === current.sortOrder ? current.sortOrder + direction : other.sortOrder;
      const newOrderB = current.sortOrder;
      await updateOnboardingSlide(current.slideId, {
        imageObjectKey: current.imageObjectKey,
        badge: current.badge,
        title: current.title,
        description: current.description,
        sortOrder: newOrderA,
        isActive: current.isActive,
      });
      await updateOnboardingSlide(other.slideId, {
        imageObjectKey: other.imageObjectKey,
        badge: other.badge,
        title: other.title,
        description: other.description,
        sortOrder: newOrderB,
        isActive: other.isActive,
      });
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not reorder slides.');
    }
  };

  const toggleActive = async (slide: OnboardingSlideItem) => {
    if (!slide.imageObjectKey) return;
    setError(null);
    try {
      await updateOnboardingSlide(slide.slideId, {
        imageObjectKey: slide.imageObjectKey,
        badge: slide.badge,
        title: slide.title,
        description: slide.description,
        sortOrder: slide.sortOrder,
        isActive: !slide.isActive,
      });
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not update slide status.');
    }
  };

  const handleDelete = async (slideId: string) => {
    if (!window.confirm('Delete this onboarding slide?')) return;
    setError(null);
    try {
      await deleteOnboardingSlide(slideId);
      if (editingId === slideId) resetForm();
      setNotice('Onboarding slide deleted.');
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not delete slide.');
    }
  };

  return (
    <div className="tf-grid-2">
      <section className="tf-card">
        <h2>{editingId ? 'Edit onboarding slide' : 'Add onboarding image slide'}</h2>
        <p className="tf-muted">
          Upload a finished onboarding image (JPEG, PNG, or WebP). Leave badge, title, and description empty to display a pure image slide.
        </p>

        {error && <div className="tf-alert tf-alert-error">{error}</div>}
        {notice && <div className="tf-alert tf-alert-success">{notice}</div>}

        <form onSubmit={handleSave} className="tf-form">
          <label className="tf-field">
            <span>Slide image</span>
            <input
              type="file"
              accept="image/jpeg,image/png,image/webp"
              disabled={uploading || saving}
              onChange={(e) => void handleFileChange(e.target.files?.[0])}
            />
            {uploading && <small className="tf-muted">Uploading image…</small>}
          </label>

          {previewUrl && (
            <div style={{ marginBottom: 12 }}>
              <img
                src={previewUrl}
                alt="Onboarding slide preview"
                style={{
                  width: '100%',
                  maxHeight: 240,
                  objectFit: 'contain',
                  borderRadius: 12,
                  border: '1px solid var(--tf-border)',
                  background: 'var(--tf-ivory)',
                }}
              />
            </div>
          )}

          <label className="tf-field">
            <span>Badge (optional)</span>
            <input
              type="text"
              maxLength={40}
              value={badge}
              onChange={(e) => setBadge(e.target.value)}
              placeholder="e.g. Precision Fit"
            />
          </label>

          <label className="tf-field">
            <span>Title (optional)</span>
            <input
              type="text"
              maxLength={100}
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              placeholder="Leave empty for image-only slide"
            />
          </label>

          <label className="tf-field">
            <span>Description (optional)</span>
            <textarea
              rows={3}
              maxLength={300}
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              placeholder="Optional subtitle underneath the image"
            />
          </label>

          <div className="tf-row">
            <label className="tf-field" style={{ flex: 1 }}>
              <span>Display order</span>
              <input
                type="number"
                min={0}
                max={1000}
                value={sortOrder}
                onChange={(e) => setSortOrder(Number(e.target.value))}
              />
            </label>
            <label className="tf-checkbox" style={{ alignSelf: 'end', paddingBottom: 10 }}>
              <input
                type="checkbox"
                checked={isActive}
                onChange={(e) => setIsActive(e.target.checked)}
              />
              <span>Show in mobile app</span>
            </label>
          </div>

          <div className="tf-actions">
            <button type="submit" className="tf-btn tf-btn-primary" disabled={uploading || saving}>
              {saving ? 'Saving…' : editingId ? 'Save slide changes' : 'Add slide'}
            </button>
            {editingId && (
              <button type="button" className="tf-btn tf-btn-secondary" onClick={resetForm}>
                Cancel edit
              </button>
            )}
          </div>
        </form>
      </section>

      <section className="tf-card">
        <h2>Current onboarding carousel ({slides.length})</h2>
        <p className="tf-muted">
          Active slides appear in order on the mobile app onboarding screen. If none are active, the app uses its default built-in slides.
        </p>

        {loading ? (
          <div className="tf-center"><RingTLoader size={48} /></div>
        ) : slides.length === 0 ? (
          <p className="tf-muted">No custom onboarding slides uploaded yet.</p>
        ) : (
          <div className="tf-stack">
            {slides.map((slide, idx) => (
              <div
                key={slide.slideId}
                style={{
                  display: 'flex',
                  gap: 14,
                  padding: 12,
                  borderRadius: 12,
                  border: '1px solid var(--tf-border)',
                  background: 'var(--tf-card)',
                  alignItems: 'center',
                }}
              >
                {slide.imageUrl ? (
                  <img
                    src={slide.imageUrl}
                    alt={slide.title ?? `Slide ${idx + 1}`}
                    style={{
                      width: 72,
                      height: 96,
                      objectFit: 'cover',
                      borderRadius: 8,
                      border: '1px solid var(--tf-border)',
                    }}
                  />
                ) : (
                  <div
                    style={{
                      width: 72,
                      height: 96,
                      borderRadius: 8,
                      background: 'var(--tf-ivory)',
                      border: '1px solid var(--tf-border)',
                    }}
                  />
                )}
                <div style={{ flex: 1 }}>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                    <strong>{slide.title ?? `Image slide #${idx + 1}`}</strong>
                    <span className={`tf-pill ${slide.isActive ? 'tf-pill-success' : ''}`}>
                      {slide.isActive ? 'Active' : 'Hidden'}
                    </span>
                  </div>
                  <div className="tf-muted" style={{ fontSize: 13, marginTop: 4 }}>
                    Order {slide.sortOrder}
                    {slide.badge ? ` • ${slide.badge}` : ' • Image-only'}
                  </div>
                  <div className="tf-actions" style={{ marginTop: 8 }}>
                    <button
                      type="button"
                      className="tf-btn tf-btn-secondary"
                      disabled={idx === 0}
                      onClick={() => void moveSlide(idx, -1)}
                    >
                      Up
                    </button>
                    <button
                      type="button"
                      className="tf-btn tf-btn-secondary"
                      disabled={idx === slides.length - 1}
                      onClick={() => void moveSlide(idx, 1)}
                    >
                      Down
                    </button>
                    <button
                      type="button"
                      className="tf-btn tf-btn-secondary"
                      onClick={() => startEdit(slide)}
                    >
                      Edit
                    </button>
                    <button
                      type="button"
                      className="tf-btn tf-btn-secondary"
                      onClick={() => void toggleActive(slide)}
                    >
                      {slide.isActive ? 'Hide' : 'Activate'}
                    </button>
                    <button
                      type="button"
                      className="tf-btn tf-btn-danger"
                      onClick={() => void handleDelete(slide.slideId)}
                    >
                      Delete
                    </button>
                  </div>
                </div>
              </div>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}

function PopupCampaignsManager() {
  const [popups, setPopups] = useState<PopupCampaignItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [editingId, setEditingId] = useState<string | null>(null);
  const [name, setName] = useState('');
  const [imageObjectKey, setImageObjectKey] = useState('');
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [targetAudience, setTargetAudience] = useState<PopupAudience>('All');
  const [targetUserIdsText, setTargetUserIdsText] = useState('');
  const [title, setTitle] = useState('');
  const [body, setBody] = useState('');
  const [ctaLabel, setCtaLabel] = useState('');
  const [ctaRoute, setCtaRoute] = useState('');
  const [startsAtLocal, setStartsAtLocal] = useState('');
  const [endsAtLocal, setEndsAtLocal] = useState('');
  const [isActive, setIsActive] = useState(true);
  const [uploading, setUploading] = useState(false);
  const [saving, setSaving] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setPopups(await fetchPopupCampaigns());
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not load popup campaigns.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const resetForm = () => {
    setEditingId(null);
    setName('');
    setImageObjectKey('');
    setPreviewUrl(null);
    setTargetAudience('All');
    setTargetUserIdsText('');
    setTitle('');
    setBody('');
    setCtaLabel('');
    setCtaRoute('');
    setStartsAtLocal('');
    setEndsAtLocal('');
    setIsActive(true);
  };

  const handleFileChange = async (file: File | undefined) => {
    if (!file) return;
    if (!ALLOWED_TYPES.includes(file.type)) {
      setError('Upload a JPEG, PNG, or WebP popup graphic.');
      return;
    }
    setUploading(true);
    setError(null);
    try {
      const slot = await requestPopupUploadUrl(file.type);
      await uploadImageToPresignedUrl(slot.uploadUrl, file);
      setImageObjectKey(slot.objectKey);
      setPreviewUrl(URL.createObjectURL(file));
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Image upload failed.');
    } finally {
      setUploading(false);
    }
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!imageObjectKey) {
      setError('Upload a popup design image first.');
      return;
    }
    const parsedUserIds = targetUserIdsText
      .split(/[\s,]+/)
      .map((s) => s.trim())
      .filter(Boolean);
    if (targetAudience === 'SpecificUsers' && parsedUserIds.length === 0) {
      setError('Enter at least one user ID when targeting Specific user IDs.');
      return;
    }
    setSaving(true);
    setError(null);
    setNotice(null);
    try {
      const payload = {
        name: name.trim(),
        imageObjectKey,
        targetAudience,
        targetUserIds: targetAudience === 'SpecificUsers' ? parsedUserIds : [],
        title: title.trim() || null,
        body: body.trim() || null,
        ctaLabel: ctaLabel.trim() || null,
        ctaRoute: ctaRoute.trim() || null,
        startsAtUtc: fromLocalInputValue(startsAtLocal),
        endsAtUtc: fromLocalInputValue(endsAtLocal),
        isActive,
      };
      if (editingId) {
        await updatePopupCampaign(editingId, payload);
        setNotice('Popup campaign updated.');
      } else {
        await createPopupCampaign(payload);
        setNotice('Popup campaign published.');
      }
      resetForm();
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save popup campaign.');
    } finally {
      setSaving(false);
    }
  };

  const startEdit = (popup: PopupCampaignItem) => {
    setEditingId(popup.popupId);
    setName(popup.name);
    setImageObjectKey(popup.imageObjectKey ?? '');
    setPreviewUrl(popup.imageUrl);
    setTargetAudience(popup.targetAudience);
    setTargetUserIdsText(popup.targetUserIds.join(', '));
    setTitle(popup.title ?? '');
    setBody(popup.body ?? '');
    setCtaLabel(popup.ctaLabel ?? '');
    setCtaRoute(popup.ctaRoute ?? '');
    setStartsAtLocal(toLocalInputValue(popup.startsAtUtc));
    setEndsAtLocal(toLocalInputValue(popup.endsAtUtc));
    setIsActive(popup.isActive);
    setError(null);
    setNotice(null);
  };

  const toggleActive = async (popup: PopupCampaignItem) => {
    if (!popup.imageObjectKey) return;
    setError(null);
    try {
      await updatePopupCampaign(popup.popupId, {
        name: popup.name,
        imageObjectKey: popup.imageObjectKey,
        targetAudience: popup.targetAudience,
        targetUserIds: popup.targetUserIds,
        title: popup.title,
        body: popup.body,
        ctaLabel: popup.ctaLabel,
        ctaRoute: popup.ctaRoute,
        startsAtUtc: popup.startsAtUtc,
        endsAtUtc: popup.endsAtUtc,
        isActive: !popup.isActive,
      });
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not toggle popup status.');
    }
  };

  const handleDelete = async (popupId: string) => {
    if (!window.confirm('Delete this popup campaign?')) return;
    setError(null);
    try {
      await deletePopupCampaign(popupId);
      if (editingId === popupId) resetForm();
      setNotice('Popup campaign deleted.');
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not delete popup.');
    }
  };

  return (
    <div className="tf-grid-2">
      <section className="tf-card">
        <h2>{editingId ? 'Edit popup campaign' : 'Upload in-app popup design'}</h2>
        <p className="tf-muted">
          Upload a promo flyer or announcement graphic and target it to all users, a specific role, or individual user IDs. Each user sees it once until dismissed.
        </p>

        {error && <div className="tf-alert tf-alert-error">{error}</div>}
        {notice && <div className="tf-alert tf-alert-success">{notice}</div>}

        <form onSubmit={handleSave} className="tf-form">
          <label className="tf-field">
            <span>Campaign name (internal)</span>
            <input
              type="text"
              required
              minLength={2}
              maxLength={100}
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder="e.g. December Festive Promo"
            />
          </label>

          <label className="tf-field">
            <span>Popup design image</span>
            <input
              type="file"
              accept="image/jpeg,image/png,image/webp"
              disabled={uploading || saving}
              onChange={(e) => void handleFileChange(e.target.files?.[0])}
            />
            {uploading && <small className="tf-muted">Uploading image…</small>}
          </label>

          {previewUrl && (
            <div style={{ marginBottom: 12 }}>
              <img
                src={previewUrl}
                alt="Popup preview"
                style={{
                  width: '100%',
                  maxHeight: 240,
                  objectFit: 'contain',
                  borderRadius: 12,
                  border: '1px solid var(--tf-border)',
                  background: 'var(--tf-ivory)',
                }}
              />
            </div>
          )}

          <label className="tf-field">
            <span>Target audience</span>
            <select
              value={targetAudience}
              onChange={(e) => setTargetAudience(e.target.value as PopupAudience)}
            >
              {AUDIENCES.map((a) => (
                <option key={a.value} value={a.value}>
                  {a.label}
                </option>
              ))}
            </select>
          </label>

          {targetAudience === 'SpecificUsers' && (
            <label className="tf-field">
              <span>Target user IDs (comma or newline separated)</span>
              <textarea
                rows={3}
                value={targetUserIdsText}
                onChange={(e) => setTargetUserIdsText(e.target.value)}
                placeholder="USR-..., USR-..."
              />
            </label>
          )}

          <label className="tf-field">
            <span>Optional headline below image</span>
            <input
              type="text"
              maxLength={100}
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              placeholder="Leave empty if text is already in your design"
            />
          </label>

          <label className="tf-field">
            <span>Optional message</span>
            <textarea
              rows={2}
              maxLength={400}
              value={body}
              onChange={(e) => setBody(e.target.value)}
            />
          </label>

          <div className="tf-row">
            <label className="tf-field" style={{ flex: 1 }}>
              <span>CTA button label (optional)</span>
              <input
                type="text"
                maxLength={40}
                value={ctaLabel}
                onChange={(e) => setCtaLabel(e.target.value)}
                placeholder="e.g. Explore Now"
              />
            </label>
            <label className="tf-field" style={{ flex: 1 }}>
              <span>Quick destination</span>
              <select
                value={QUICK_CTA_ROUTES.some((r) => r.route === ctaRoute) ? ctaRoute : '__custom'}
                onChange={(e) => {
                  if (e.target.value !== '__custom') setCtaRoute(e.target.value);
                }}
              >
                {QUICK_CTA_ROUTES.map((r) => (
                  <option key={r.label} value={r.route}>
                    {r.label}
                  </option>
                ))}
                <option value="__custom">Custom route…</option>
              </select>
            </label>
          </div>

          <label className="tf-field">
            <span>In-app route (optional, starts with /)</span>
            <input
              type="text"
              maxLength={200}
              value={ctaRoute}
              onChange={(e) => setCtaRoute(e.target.value)}
              placeholder="/customer/custom-requests/new"
            />
          </label>

          <div className="tf-row">
            <label className="tf-field" style={{ flex: 1 }}>
              <span>Starts at (optional)</span>
              <input
                type="datetime-local"
                value={startsAtLocal}
                onChange={(e) => setStartsAtLocal(e.target.value)}
              />
            </label>
            <label className="tf-field" style={{ flex: 1 }}>
              <span>Ends at (optional)</span>
              <input
                type="datetime-local"
                value={endsAtLocal}
                onChange={(e) => setEndsAtLocal(e.target.value)}
              />
            </label>
          </div>

          <label className="tf-checkbox">
            <input
              type="checkbox"
              checked={isActive}
              onChange={(e) => setIsActive(e.target.checked)}
            />
            <span>Active (show to matching users)</span>
          </label>

          <div className="tf-actions">
            <button type="submit" className="tf-btn tf-btn-primary" disabled={uploading || saving}>
              {saving ? 'Saving…' : editingId ? 'Save popup changes' : 'Publish popup'}
            </button>
            {editingId && (
              <button type="button" className="tf-btn tf-btn-secondary" onClick={resetForm}>
                Cancel edit
              </button>
            )}
          </div>
        </form>
      </section>

      <section className="tf-card">
        <h2>Popup campaigns ({popups.length})</h2>
        <p className="tf-muted">
          Track active campaigns, target audiences, and how many users have already seen and dismissed each design.
        </p>

        {loading ? (
          <div className="tf-center"><RingTLoader size={48} /></div>
        ) : popups.length === 0 ? (
          <p className="tf-muted">No popup campaigns created yet.</p>
        ) : (
          <div className="tf-stack">
            {popups.map((popup) => (
              <div
                key={popup.popupId}
                style={{
                  display: 'flex',
                  gap: 14,
                  padding: 12,
                  borderRadius: 12,
                  border: '1px solid var(--tf-border)',
                  background: 'var(--tf-card)',
                  alignItems: 'center',
                }}
              >
                {popup.imageUrl ? (
                  <img
                    src={popup.imageUrl}
                    alt={popup.name}
                    style={{
                      width: 72,
                      height: 96,
                      objectFit: 'cover',
                      borderRadius: 8,
                      border: '1px solid var(--tf-border)',
                    }}
                  />
                ) : (
                  <div
                    style={{
                      width: 72,
                      height: 96,
                      borderRadius: 8,
                      background: 'var(--tf-ivory)',
                      border: '1px solid var(--tf-border)',
                    }}
                  />
                )}
                <div style={{ flex: 1 }}>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                    <strong>{popup.name}</strong>
                    <span className={`tf-pill ${popup.isActive ? 'tf-pill-success' : ''}`}>
                      {popup.isActive ? 'Active' : 'Paused'}
                    </span>
                    <span className="tf-pill">
                      {formatAudience(popup.targetAudience, popup.targetUserIds.length)}
                    </span>
                  </div>
                  <div className="tf-muted" style={{ fontSize: 13, marginTop: 4 }}>
                    Dismissed by {popup.dismissalCount} {popup.dismissalCount === 1 ? 'user' : 'users'}
                    {popup.ctaRoute ? ` • Links to ${popup.ctaRoute}` : ''}
                  </div>
                  <div className="tf-actions" style={{ marginTop: 8 }}>
                    <button
                      type="button"
                      className="tf-btn tf-btn-secondary"
                      onClick={() => startEdit(popup)}
                    >
                      Edit
                    </button>
                    <button
                      type="button"
                      className="tf-btn tf-btn-secondary"
                      onClick={() => void toggleActive(popup)}
                    >
                      {popup.isActive ? 'Pause' : 'Activate'}
                    </button>
                    <button
                      type="button"
                      className="tf-btn tf-btn-danger"
                      onClick={() => void handleDelete(popup.popupId)}
                    >
                      Delete
                    </button>
                  </div>
                </div>
              </div>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}
