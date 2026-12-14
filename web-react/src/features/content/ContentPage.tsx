import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  createOnboardingSlide,
  createPopupCampaign,
  deleteOnboardingSlide,
  deletePopupCampaign,
  fetchOnboardingSlides,
  fetchPopupCampaigns,
  fetchPopupResponses,
  requestOnboardingUploadUrl,
  requestPopupUploadUrl,
  updateOnboardingSlide,
  updatePopupCampaign,
  uploadImageToPresignedUrl,
  type OnboardingSlideItem,
  type PopupAudience,
  type PopupCampaignItem,
  type PopupKind,
  type PopupQuestionItem,
  type PopupQuestionKind,
  type PopupResponsesSummary,
} from '../../shared/api/content';

interface EditableQuestion {
  id: string;
  prompt: string;
  kind: PopupQuestionKind;
  optionsText: string;
  required: boolean;
}

const QUESTION_KINDS: Array<{ value: PopupQuestionKind; label: string }> = [
  { value: 'SingleChoice', label: 'Single choice' },
  { value: 'MultipleChoice', label: 'Multiple choice' },
  { value: 'Rating', label: 'Rating (1–5 stars)' },
  { value: 'Text', label: 'Open text' },
];

function createEmptyQuestion(index: number): EditableQuestion {
  return {
    id: `q${index + 1}`,
    prompt: '',
    kind: 'SingleChoice',
    optionsText: 'Yes\nNo',
    required: true,
  };
}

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
  const [kind, setKind] = useState<PopupKind>('Graphic');
  const [imageObjectKey, setImageObjectKey] = useState('');
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [questions, setQuestions] = useState<EditableQuestion[]>([createEmptyQuestion(0)]);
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

  const [selectedResponses, setSelectedResponses] = useState<PopupResponsesSummary | null>(null);
  const [responsesLoading, setResponsesLoading] = useState(false);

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
    setKind('Graphic');
    setImageObjectKey('');
    setPreviewUrl(null);
    setQuestions([createEmptyQuestion(0)]);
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
    if (kind === 'Graphic' && !imageObjectKey) {
      setError('Upload a popup design image first.');
      return;
    }
    let payloadQuestions: PopupQuestionItem[] | null = null;
    if (kind === 'Questionnaire') {
      if (questions.length === 0) {
        setError('Add at least one question to the questionnaire.');
        return;
      }
      payloadQuestions = [];
      for (let i = 0; i < questions.length; i++) {
        const q = questions[i];
        const prompt = q.prompt.trim();
        if (!prompt) {
          setError(`Question #${i + 1} needs a prompt.`);
          return;
        }
        const options =
          q.kind === 'SingleChoice' || q.kind === 'MultipleChoice'
            ? q.optionsText
                .split(/[\n,]+/)
                .map((s) => s.trim())
                .filter(Boolean)
            : [];
        if ((q.kind === 'SingleChoice' || q.kind === 'MultipleChoice') && options.length < 2) {
          setError(`Question #${i + 1} needs at least 2 options.`);
          return;
        }
        payloadQuestions.push({
          id: q.id.trim() || `q${i + 1}`,
          prompt,
          kind: q.kind,
          options,
          required: q.required,
        });
      }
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
        kind,
        imageObjectKey: imageObjectKey || null,
        questions: payloadQuestions,
        targetAudience,
        targetUserIds: targetAudience === 'SpecificUsers' ? parsedUserIds : [],
        title: title.trim() || null,
        body: body.trim() || null,
        ctaLabel: ctaLabel.trim() || null,
        ctaRoute: kind === 'Graphic' ? ctaRoute.trim() || null : null,
        startsAtUtc: fromLocalInputValue(startsAtLocal),
        endsAtUtc: fromLocalInputValue(endsAtLocal),
        isActive,
      };
      if (editingId) {
        await updatePopupCampaign(editingId, payload);
        setNotice(kind === 'Questionnaire' ? 'Questionnaire updated.' : 'Popup campaign updated.');
      } else {
        await createPopupCampaign(payload);
        setNotice(kind === 'Questionnaire' ? 'Questionnaire published.' : 'Popup campaign published.');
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
    setKind(popup.kind ?? 'Graphic');
    setImageObjectKey(popup.imageObjectKey ?? '');
    setPreviewUrl(popup.imageUrl);
    setQuestions(
      popup.questions && popup.questions.length > 0
        ? popup.questions.map((q) => ({
            id: q.id,
            prompt: q.prompt,
            kind: q.kind,
            optionsText: q.options.join('\n'),
            required: q.required,
          }))
        : [createEmptyQuestion(0)],
    );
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
    if (popup.kind === 'Graphic' && !popup.imageObjectKey) return;
    setError(null);
    try {
      await updatePopupCampaign(popup.popupId, {
        name: popup.name,
        kind: popup.kind,
        imageObjectKey: popup.imageObjectKey,
        questions: popup.questions,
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
      if (selectedResponses?.popupId === popupId) setSelectedResponses(null);
      setNotice('Popup campaign deleted.');
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not delete popup.');
    }
  };

  const openResponses = async (popupId: string) => {
    setResponsesLoading(true);
    setError(null);
    try {
      setSelectedResponses(await fetchPopupResponses(popupId));
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not load questionnaire responses.');
    } finally {
      setResponsesLoading(false);
    }
  };

  const updateQuestion = (index: number, patch: Partial<EditableQuestion>) => {
    setQuestions((prev) => prev.map((q, i) => (i === index ? { ...q, ...patch } : q)));
  };

  const removeQuestion = (index: number) => {
    setQuestions((prev) => prev.filter((_, i) => i !== index));
  };

  return (
    <div className="tf-grid-2">
      <section className="tf-card">
        <h2>
          {editingId
            ? 'Edit popup campaign'
            : kind === 'Questionnaire'
              ? 'Create pop-up questionnaire'
              : 'Upload in-app popup design'}
        </h2>
        <p className="tf-muted">
          Publish either a promo graphic or an interactive survey questionnaire targeted to all users, a specific role, or individual user IDs.
        </p>

        {error && <div className="tf-alert tf-alert-error">{error}</div>}
        {notice && <div className="tf-alert tf-alert-success">{notice}</div>}

        <form onSubmit={handleSave} className="tf-form">
          <div className="tf-tabs" role="tablist" aria-label="Popup campaign type" style={{ marginBottom: 8 }}>
            <button
              type="button"
              role="tab"
              aria-selected={kind === 'Graphic'}
              className={`tf-tab ${kind === 'Graphic' ? 'is-active' : ''}`}
              onClick={() => setKind('Graphic')}
            >
              Graphic promo
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={kind === 'Questionnaire'}
              className={`tf-tab ${kind === 'Questionnaire' ? 'is-active' : ''}`}
              onClick={() => setKind('Questionnaire')}
            >
              Questionnaire survey
            </button>
          </div>

          <label className="tf-field">
            <span>Campaign name (internal)</span>
            <input
              type="text"
              required
              minLength={2}
              maxLength={100}
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder={kind === 'Questionnaire' ? 'e.g. Post-Delivery Feedback Survey' : 'e.g. December Festive Promo'}
            />
          </label>

          <label className="tf-field">
            <span>{kind === 'Questionnaire' ? 'Optional banner image' : 'Popup design image'}</span>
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
              {kind === 'Questionnaire' && (
                <button
                  type="button"
                  className="tf-link-button"
                  onClick={() => {
                    setImageObjectKey('');
                    setPreviewUrl(null);
                  }}
                >
                  Remove banner image
                </button>
              )}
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
            <span>{kind === 'Questionnaire' ? 'Questionnaire headline' : 'Optional headline below image'}</span>
            <input
              type="text"
              maxLength={100}
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              placeholder={kind === 'Questionnaire' ? 'e.g. Quick 30-second survey' : 'Leave empty if text is already in your design'}
            />
          </label>

          <label className="tf-field">
            <span>{kind === 'Questionnaire' ? 'Intro message (optional)' : 'Optional message'}</span>
            <textarea
              rows={2}
              maxLength={400}
              value={body}
              onChange={(e) => setBody(e.target.value)}
            />
          </label>

          {kind === 'Questionnaire' ? (
            <div className="tf-stack" style={{ gap: 10 }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <strong>Questions ({questions.length}/10)</strong>
                <button
                  type="button"
                  className="tf-btn tf-btn-secondary"
                  disabled={questions.length >= 10}
                  onClick={() => setQuestions((prev) => [...prev, createEmptyQuestion(prev.length)])}
                >
                  + Add question
                </button>
              </div>
              {questions.map((q, idx) => (
                <div
                  key={`${q.id}-${idx}`}
                  style={{
                    padding: 12,
                    borderRadius: 10,
                    border: '1px solid var(--tf-border)',
                    background: 'var(--tf-ivory)',
                    display: 'flex',
                    flexDirection: 'column',
                    gap: 8,
                  }}
                >
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <strong>Question #{idx + 1}</strong>
                    {questions.length > 1 && (
                      <button
                        type="button"
                        className="tf-link-button"
                        onClick={() => removeQuestion(idx)}
                      >
                        Remove
                      </button>
                    )}
                  </div>
                  <label className="tf-field">
                    <span>Prompt</span>
                    <input
                      type="text"
                      maxLength={200}
                      value={q.prompt}
                      onChange={(e) => updateQuestion(idx, { prompt: e.target.value })}
                      placeholder="e.g. How satisfied are you with TailorFit delivery?"
                    />
                  </label>
                  <div className="tf-row" style={{ gap: 8 }}>
                    <label className="tf-field" style={{ flex: 1 }}>
                      <span>Answer type</span>
                      <select
                        value={q.kind}
                        onChange={(e) => updateQuestion(idx, { kind: e.target.value as PopupQuestionKind })}
                      >
                        {QUESTION_KINDS.map((k) => (
                          <option key={k.value} value={k.value}>
                            {k.label}
                          </option>
                        ))}
                      </select>
                    </label>
                    <label className="tf-checkbox" style={{ alignSelf: 'end', paddingBottom: 10 }}>
                      <input
                        type="checkbox"
                        checked={q.required}
                        onChange={(e) => updateQuestion(idx, { required: e.target.checked })}
                      />
                      <span>Required</span>
                    </label>
                  </div>
                  {(q.kind === 'SingleChoice' || q.kind === 'MultipleChoice') && (
                    <label className="tf-field">
                      <span>Options (one per line, 2–8 options)</span>
                      <textarea
                        rows={3}
                        value={q.optionsText}
                        onChange={(e) => updateQuestion(idx, { optionsText: e.target.value })}
                        placeholder={'Instagram\nFriend referral\nSearch'}
                      />
                    </label>
                  )}
                </div>
              ))}
              <label className="tf-field">
                <span>Submit button label (optional)</span>
                <input
                  type="text"
                  maxLength={40}
                  value={ctaLabel}
                  onChange={(e) => setCtaLabel(e.target.value)}
                  placeholder="Submit answers"
                />
              </label>
            </div>
          ) : (
            <>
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
            </>
          )}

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
              {saving
                ? 'Saving…'
                : editingId
                  ? 'Save popup changes'
                  : kind === 'Questionnaire'
                    ? 'Publish questionnaire'
                    : 'Publish popup'}
            </button>
            {editingId && (
              <button type="button" className="tf-btn tf-btn-secondary" onClick={resetForm}>
                Cancel edit
              </button>
            )}
          </div>
        </form>
      </section>

      <div className="tf-stack">
        <section className="tf-card">
          <h2>Popup campaigns ({popups.length})</h2>
          <p className="tf-muted">
            Track active campaigns, target audiences, dismissals, and questionnaire responses.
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
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'center',
                        fontSize: 11,
                        textAlign: 'center',
                        padding: 4,
                        color: 'var(--tf-ink-muted)',
                      }}
                    >
                      {popup.kind === 'Questionnaire' ? 'Survey' : 'Graphic'}
                    </div>
                  )}
                  <div style={{ flex: 1 }}>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                      <strong>{popup.name}</strong>
                      <span className="tf-pill">
                        {popup.kind === 'Questionnaire' ? 'Questionnaire' : 'Graphic'}
                      </span>
                      <span className={`tf-pill ${popup.isActive ? 'tf-pill-success' : ''}`}>
                        {popup.isActive ? 'Active' : 'Paused'}
                      </span>
                      <span className="tf-pill">
                        {formatAudience(popup.targetAudience, popup.targetUserIds.length)}
                      </span>
                    </div>
                    <div className="tf-muted" style={{ fontSize: 13, marginTop: 4 }}>
                      Dismissed by {popup.dismissalCount} {popup.dismissalCount === 1 ? 'user' : 'users'}
                      {popup.kind === 'Questionnaire'
                        ? ` • ${popup.responseCount} ${popup.responseCount === 1 ? 'response' : 'responses'}`
                        : popup.ctaRoute
                          ? ` • Links to ${popup.ctaRoute}`
                          : ''}
                    </div>
                    <div className="tf-actions" style={{ marginTop: 8 }}>
                      {popup.kind === 'Questionnaire' && (
                        <button
                          type="button"
                          className="tf-btn tf-btn-primary"
                          onClick={() => void openResponses(popup.popupId)}
                        >
                          View responses ({popup.responseCount})
                        </button>
                      )}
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

        {(responsesLoading || selectedResponses) && (
          <section className="tf-card" aria-label="Questionnaire responses">
            <div className="tf-section-head">
              <h3>
                {selectedResponses ? `Responses: ${selectedResponses.name}` : 'Loading responses…'}
              </h3>
              <button
                type="button"
                className="tf-link-button"
                onClick={() => setSelectedResponses(null)}
              >
                Close
              </button>
            </div>
            {responsesLoading ? (
              <div className="tf-center"><RingTLoader size={36} /></div>
            ) : selectedResponses ? (
              <div className="tf-stack" style={{ gap: 14 }}>
                <p className="tf-muted">
                  Total submissions: <strong>{selectedResponses.totalResponses}</strong>
                </p>
                {selectedResponses.questions.map((q) => (
                  <div
                    key={q.questionId}
                    style={{
                      padding: 12,
                      borderRadius: 10,
                      border: '1px solid var(--tf-border)',
                      background: 'var(--tf-ivory)',
                    }}
                  >
                    <strong>{q.prompt}</strong>
                    <div className="tf-muted" style={{ fontSize: 12, marginTop: 2 }}>
                      {q.kind} · {q.totalAnswers} {q.totalAnswers === 1 ? 'answer' : 'answers'}
                    </div>
                    {(q.kind === 'SingleChoice' || q.kind === 'MultipleChoice') && (
                      <ul className="tf-plain-list" style={{ marginTop: 8 }}>
                        {Object.entries(q.optionCounts).map(([opt, count]) => (
                          <li key={opt}>
                            {opt}: <strong>{count}</strong>
                          </li>
                        ))}
                      </ul>
                    )}
                    {q.kind === 'Rating' && (
                      <p style={{ marginTop: 8 }}>
                        Average rating:{' '}
                        <strong>{q.averageRating != null ? `${q.averageRating} / 5` : 'No ratings yet'}</strong>
                      </p>
                    )}
                    {q.kind === 'Text' && (
                      q.sampleTextAnswers.length === 0 ? (
                        <p className="tf-muted" style={{ marginTop: 8 }}>No text responses yet.</p>
                      ) : (
                        <ul className="tf-plain-list" style={{ marginTop: 8 }}>
                          {q.sampleTextAnswers.map((ans, idx) => (
                            <li key={idx}>“{ans}”</li>
                          ))}
                        </ul>
                      )
                    )}
                  </div>
                ))}
              </div>
            ) : null}
          </section>
        )}
      </div>
    </div>
  );
}
