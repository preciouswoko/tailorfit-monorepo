#!/usr/bin/env node
// Loads test accounts for the closed beta into a STAGING API: verified tailors with published designs, a rider who can
// go online and a customer with measurements. It only calls the public API, so every rule the apps follow applies.
// Safe to run again: it signs in to accounts that exist and adds only what is missing.
//
//   node ops/beta/load-test-data.mjs          load or repair the test data
//   node ops/beta/load-test-data.mjs hide     take the test tailors and rider out of the app (load brings them back)
//
// Settings are environment variables; see ops/beta/README.md. No dependencies (Node 20+).

import crypto from 'node:crypto';
import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { CUSTOMER, RIDERS, TAILORS } from './test-data.mjs';

const IMAGES = path.join(path.dirname(fileURLToPath(import.meta.url)), 'images');
const DEVICE_ID = 'tailorfit-beta-loader';
const MIN_PASSWORD_LENGTH = 12;
const RATE_LIMIT_RETRIES = 3;
const DOCUMENT_IMAGE = 'test-document.jpg';
const HIDE_REASON = 'Test data taken out of the app.';

class ApiError extends Error {
  constructor(method, route, status, message) {
    super(`${method} ${route} answered ${status}: ${message}`);
    this.status = status;
  }
}

function readSettings() {
  const required = ['API_BASE_URL', 'ADMIN_EMAIL', 'ADMIN_PASSWORD', 'TEST_EMAIL', 'TEST_PASSWORD'];
  const missing = required.filter((name) => !process.env[name]?.trim());
  if (missing.length > 0) throw new Error(`Not set: ${missing.join(', ')}. See ops/beta/README.md.`);

  const api = new URL(process.env.API_BASE_URL.trim());
  const isLocal = ['localhost', '127.0.0.1'].includes(api.hostname);
  if (api.protocol !== 'https:' && !isLocal) throw new Error('API_BASE_URL must start with https://.');

  const testEmail = process.env.TEST_EMAIL.trim().toLowerCase();
  if (!/^[^@\s+]+@[^@\s]+$/.test(testEmail)) throw new Error('TEST_EMAIL must be a plain address without a "+".');
  if (process.env.TEST_PASSWORD.length < MIN_PASSWORD_LENGTH)
    throw new Error(`TEST_PASSWORD must be at least ${MIN_PASSWORD_LENGTH} characters.`);

  return {
    api: api.origin,
    admin: { email: process.env.ADMIN_EMAIL.trim(), password: process.env.ADMIN_PASSWORD },
    testEmail,
    testPassword: process.env.TEST_PASSWORD,
    area: readArea(),
  };
}

/** Where the test tailors work. Riders are only offered trips that start within 15 km of them. */
function readArea() {
  const city = process.env.TEST_CITY?.trim() || 'Lagos';
  const region = process.env.TEST_REGION?.trim() || city;
  const latitude = Number(process.env.TEST_LATITUDE?.trim() || 6.6018);
  const longitude = Number(process.env.TEST_LONGITUDE?.trim() || 3.3515);
  if (!(Math.abs(latitude) <= 90) || !(Math.abs(longitude) <= 180))
    throw new Error('TEST_LATITUDE and TEST_LONGITUDE must be map coordinates such as 6.6018 and 3.3515.');
  return { city, region, latitude, longitude };
}

class Client {
  constructor(api, token = null) {
    this.api = api;
    this.token = token;
  }

  get = (route) => this.send('GET', route);
  post = (route, body) => this.send('POST', route, body);
  put = (route, body) => this.send('PUT', route, body);
  delete = (route) => this.send('DELETE', route);

  /** The response body, or null when the API answers 404. */
  async find(route) {
    try {
      return await this.get(route);
    } catch (error) {
      if (error.status === 404) return null;
      throw error;
    }
  }

  async send(method, route, body) {
    for (let attempt = 0; ; attempt++) {
      const response = await fetch(this.api + route, {
        method,
        headers: {
          'X-TailorFit-Device-Id': DEVICE_ID,
          'User-Agent': DEVICE_ID,
          ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
          ...(this.token ? { Authorization: `Bearer ${this.token}` } : {}),
        },
        body: body === undefined ? undefined : JSON.stringify(body),
      });
      const text = await response.text();
      if (response.status === 429 && attempt < RATE_LIMIT_RETRIES) {
        const seconds = Number(response.headers.get('retry-after')) || 60;
        console.log(`  The API asked us to slow down; waiting ${seconds} s...`);
        await new Promise((resolve) => setTimeout(resolve, seconds * 1000));
        continue;
      }
      if (!response.ok) throw new ApiError(method, route, response.status, messageIn(text));
      return text ? JSON.parse(text) : null;
    }
  }
}

function messageIn(text) {
  try {
    const body = JSON.parse(text);
    return body.message ?? body.error ?? body.detail ?? body.title ?? text;
  } catch {
    return text.slice(0, 300) || 'no message';
  }
}

async function signIn(api, email, password) {
  const session = await new Client(api).post('/api/auth/login', { email, password });
  if (!session.token)
    throw new Error('An account needs an emailed sign-in code here, so the loader can\'t use it. Use a new TEST_EMAIL.');
  return new Client(api, session.token);
}

/** Registers the account, or signs in when it already exists. */
async function openAccount(settings, person, role) {
  const email = addressFor(settings.testEmail, person.key);
  const documents = await new Client(settings.api).get(`/api/legal/documents/current?role=${role}`);
  try {
    const session = await new Client(settings.api).post('/api/auth/register', {
      email,
      password: settings.testPassword,
      fullName: person.fullName,
      role,
      phoneNumber: phoneFor(email),
      acceptedTerms: documents.map(({ kind, version }) => ({ kind, version })),
      gender: person.gender,
    });
    return new Client(settings.api, session.token);
  } catch (error) {
    if (error.status !== 409) throw error;
    return signIn(settings.api, email, settings.testPassword);
  }
}

/** Every account's email reaches one inbox: ada@gmail.com becomes ada+tf-tailor1@gmail.com. */
function addressFor(testEmail, key) {
  const [name, domain] = testEmail.split('@');
  return `${name}+tf-${key}@${domain}`;
}

/** A number no real person has: Nigerian numbers never start with 000 after the country code. */
function phoneFor(seed) {
  const digits = crypto.createHash('sha256').update(seed).digest().readUInt32BE(0) % 10_000_000;
  return `+234000${String(digits).padStart(7, '0')}`;
}

async function upload(url, fileName) {
  const response = await fetch(url, {
    method: 'PUT',
    headers: { 'Content-Type': 'image/jpeg' },
    body: await fs.readFile(path.join(IMAGES, fileName)),
  });
  if (!response.ok) throw new Error(`Photo storage refused ${fileName} (${response.status}). Check the R2 settings on the API.`);
}

async function saveNextOfKin(client, person) {
  await client.put('/api/compliance/me/next-of-kin', {
    fullName: `Test Relative of ${person.fullName}`,
    relationship: 'Sibling',
    phoneNumber: phoneFor(`kin:${person.key}`),
    address: '1 Test Street',
  });
}

/** Replaces the documents and submits them; an earlier run may have stopped before an upload finished. */
async function submitDocuments(client, { profileRoute, documentsRoute, existing, types }) {
  for (const document of existing) await client.delete(`${documentsRoute}/${document.documentId}`);
  for (const type of types) {
    const { uploadUrl } = await client.post(documentsRoute, { type, contentType: 'image/jpeg' });
    await upload(uploadUrl, DOCUMENT_IMAGE);
  }
  return client.post(`${profileRoute}/kyc/submit`);
}

const canSubmit = (profile) => ['Draft', 'Rejected'].includes(profile.status);

async function loadTailor(settings, admin, tailor) {
  const client = await openAccount(settings, tailor, 'Tailor');
  let profile = await client.find('/api/tailors/me');
  // Saving an unchanged profile could send a verified tailor back to review, so it is written once.
  profile ??= await client.put('/api/tailors/me', {
    businessName: tailor.businessName,
    bio: tailor.bio,
    address: { line: tailor.street, city: settings.area.city, region: settings.area.region, countryCode: 'NG', postalCode: null },
    latitude: settings.area.latitude + tailor.northOffset,
    longitude: settings.area.longitude + tailor.eastOffset,
    priceBand: tailor.priceBand,
    leadTimeDays: tailor.leadTimeDays,
  });
  await saveNextOfKin(client, tailor);

  if (profile.photos.length === 0) {
    const { uploadUrl } = await client.post('/api/tailors/me/photos', { contentType: 'image/jpeg' });
    await upload(uploadUrl, tailor.designs[0].image);
  }
  if (canSubmit(profile)) {
    profile = await submitDocuments(client, {
      profileRoute: '/api/tailors/me',
      documentsRoute: '/api/tailors/me/kyc-documents',
      existing: profile.kycDocuments,
      types: ['GovernmentId', 'Portfolio'],
    });
  }
  if (profile.status === 'Pending') await admin.post(`/api/admin/tailors/${profile.tailorId}/verify`);

  const { items: designs } = await client.get('/api/tailors/me/designs?pageSize=100');
  for (const design of tailor.designs) await loadDesign(client, design, designs.find((d) => d.title === design.title));
  return { who: tailor.businessName, role: 'Tailor', key: tailor.key };
}

async function loadDesign(client, { image, ...details }, existing) {
  if (existing?.status === 'Published') return;
  const design = existing ?? (await client.post('/api/tailors/me/designs', { ...details, isAvailable: true }));
  const route = `/api/tailors/me/designs/${design.designId}`;
  for (const photo of design.photos) await client.delete(`${route}/photos/${photo.photoId}`);
  const { uploadUrl } = await client.post(`${route}/photos`, { contentType: 'image/jpeg' });
  await upload(uploadUrl, image);
  await client.post(`${route}/publish`);
}

async function loadRider(settings, admin, rider) {
  const client = await openAccount(settings, rider, 'Rider');
  let profile = await client.find('/api/riders/me');
  profile ??= await client.put('/api/riders/me', {
    vehicleType: 'Motorcycle',
    plateNumber: rider.plateNumber,
    licenceNumber: rider.licenceNumber,
    licenceExpiry: `${new Date().getUTCFullYear() + 3}-12-31`,
    city: settings.area.city,
    countryCode: 'NG',
  });
  await saveNextOfKin(client, rider);

  if (canSubmit(profile)) {
    profile = await submitDocuments(client, {
      profileRoute: '/api/riders/me',
      documentsRoute: '/api/riders/me/documents',
      existing: profile.documents,
      types: ['LicencePhoto', 'VehiclePhoto'],
    });
  }
  if (profile.status === 'Pending') await admin.post(`/api/admin/riders/${profile.riderId}/verify`);
  await loadGuarantors(client, admin, rider);
  return { who: rider.fullName, role: 'Rider', key: rider.key };
}

/** A rider needs two guarantors, and one of them verified, before going online. */
async function loadGuarantors(client, admin, rider) {
  let { guarantors, guarantorsRequired } = await client.get('/api/compliance/me');
  for (let number = guarantors.length + 1; number <= guarantorsRequired; number++) {
    const guarantor = await client.post('/api/compliance/me/guarantors', {
      fullName: `Test Guarantor ${number}`,
      phoneNumber: phoneFor(`guarantor:${rider.key}:${number}`),
      address: `${number} Test Street`,
      occupation: 'Trader',
      relationship: 'Friend',
      idType: 'NIN',
      idNumber: `TEST${rider.key}${number}`.toUpperCase(),
    });
    guarantors = [...guarantors, guarantor];
  }
  if (guarantors.some((g) => g.status === 'Verified')) return;
  const pending = guarantors.find((g) => g.status === 'Pending');
  if (!pending) throw new Error(`${rider.fullName} has no guarantor waiting for review. Fix it in the admin portal.`);
  await admin.post(`/api/admin/compliance/guarantors/${pending.id}/verify`, {
    contactChecked: true,
    idChecked: true,
    addressChecked: true,
    notes: 'Test data, not a real person.',
  });
}

async function loadCustomer(settings, customer) {
  const client = await openAccount(settings, customer, 'Customer');
  await saveNextOfKin(client, customer);
  const sets = await client.get('/api/measurements/sets');
  for (const set of customer.measurements) {
    if (!sets.some((s) => s.name === set.name)) await client.post('/api/measurements/sets', set);
  }
  return { who: customer.fullName, role: 'Customer', key: customer.key };
}

async function load(settings, admin) {
  const accounts = [];
  const add = async (label, work) => {
    console.log(`Loading ${label}...`);
    accounts.push(await work());
  };
  for (const tailor of TAILORS) await add(tailor.businessName, () => loadTailor(settings, admin, tailor));
  for (const rider of RIDERS) await add(rider.fullName, () => loadRider(settings, admin, rider));
  await add(CUSTOMER.fullName, () => loadCustomer(settings, CUSTOMER));

  console.log(`\nReady near ${settings.area.city}. Sign in with TEST_PASSWORD and TEST_EMAIL plus the ending shown:`);
  // The address itself stays out of the log: it belongs to a person.
  for (const { who, role, key } of accounts) console.log(`  ${role.padEnd(9)} ${who.padEnd(28)} +tf-${key}`);
}

async function hide(settings, admin) {
  const hideOne = async (person, profileRoute, adminRoute, idField) => {
    const client = await signIn(settings.api, addressFor(settings.testEmail, person.key), settings.testPassword);
    const profile = await client.find(profileRoute);
    const visible = profile && ['Verified', 'Pending'].includes(profile.status);
    if (visible) await admin.post(`${adminRoute}/${profile[idField]}/reject`, { reason: HIDE_REASON });
    console.log(`${person.businessName ?? person.fullName}: ${visible ? 'hidden' : 'already hidden'}`);
  };
  for (const tailor of TAILORS) await hideOne(tailor, '/api/tailors/me', '/api/admin/tailors', 'tailorId');
  for (const rider of RIDERS) await hideOne(rider, '/api/riders/me', '/api/admin/riders', 'riderId');
}

const ACTIONS = { load, hide };

async function main() {
  const action = ACTIONS[process.argv[2] ?? 'load'];
  if (!action) throw new Error(`Use one of: ${Object.keys(ACTIONS).join(', ')}.`);
  const settings = readSettings();
  await action(settings, await signIn(settings.api, settings.admin.email, settings.admin.password));
}

main().catch((error) => {
  console.error(`\nStopped: ${error.message}\nFix this and run it again; it carries on from what is already there.`);
  process.exit(1);
});
