// The people and designs load-test-data.mjs creates. Business names end in "(Test)" so nobody mistakes them for real
// tailors. Prices are in kobo. Offsets are degrees from the chosen map point (0.01 is about 1.1 km).

const naira = (amount) => amount * 100;

export const TAILORS = [
  {
    key: 'tailor1',
    fullName: 'Test Tailor One',
    gender: 'Male',
    businessName: 'Oxblood Atelier (Test)',
    bio: 'Test shop. Agbada, senator and kaftan sets for men.',
    street: '1 Test Street',
    northOffset: 0.004,
    eastOffset: 0.003,
    priceBand: 'Premium',
    leadTimeDays: 14,
    designs: [
      { title: 'Grand Agbada', description: 'Three-piece agbada with gold embroidery.', category: 'Agbada', priceMinor: naira(120_000), turnaroundDays: 14, image: 'grand-agbada.jpg' },
      { title: 'Senator Set', description: 'Slim senator top and trousers with gold piping.', category: 'Senator', priceMinor: naira(45_000), turnaroundDays: 7, image: 'senator-set.jpg' },
      { title: 'Adire Kaftan', description: 'Long kaftan in indigo adire.', category: 'Kaftan', priceMinor: naira(38_000), turnaroundDays: 7, image: 'adire-kaftan.jpg' },
    ],
  },
  {
    key: 'tailor2',
    fullName: 'Test Tailor Two',
    gender: 'Female',
    businessName: 'Champagne Stitches (Test)',
    bio: 'Test shop. Ankara, lace and aso-oke for women.',
    street: '2 Test Street',
    northOffset: -0.012,
    eastOffset: 0.01,
    priceBand: 'Standard',
    leadTimeDays: 10,
    designs: [
      { title: 'Ankara Gown', description: 'Fitted ankara gown with a matching headwrap.', category: 'Gown', priceMinor: naira(55_000), turnaroundDays: 10, image: 'ankara-gown.jpg' },
      { title: 'Iro and Buba', description: 'Lace buba with an aso-oke wrapper and gele.', category: 'SkirtAndBlouse', priceMinor: naira(65_000), turnaroundDays: 10, image: 'iro-and-buba.jpg' },
      { title: 'Lace Wedding Gown', description: 'Full lace gown for the big day.', category: 'Bridal', priceMinor: naira(180_000), turnaroundDays: 21, image: 'lace-gown.jpg' },
    ],
  },
  {
    key: 'tailor3',
    fullName: 'Test Tailor Three',
    gender: 'Male',
    businessName: 'Everyday Fits (Test)',
    bio: 'Test shop. Suits, shirts and children\'s wear at everyday prices.',
    street: '3 Test Street',
    northOffset: 0.015,
    eastOffset: -0.014,
    priceBand: 'Budget',
    leadTimeDays: 5,
    designs: [
      { title: 'Two-Piece Suit', description: 'Navy two-button suit.', category: 'Suit', priceMinor: naira(95_000), turnaroundDays: 14, image: 'two-piece-suit.jpg' },
      { title: 'Check Shirt', description: 'Long-sleeve cotton check shirt.', category: 'Shirt', priceMinor: naira(15_000), turnaroundDays: 5, image: 'check-shirt.jpg' },
      { title: 'Kids Agbada', description: 'Small agbada with a cap, ages 3 to 10.', category: 'Kids', priceMinor: naira(28_000), turnaroundDays: 7, image: 'kids-agbada.jpg' },
    ],
  },
];

export const RIDERS = [
  { key: 'rider1', fullName: 'Test Rider One', gender: 'Male', plateNumber: 'TST-101-AA', licenceNumber: 'TESTLIC0001' },
];

export const CUSTOMER = {
  key: 'customer1',
  fullName: 'Test Customer One',
  gender: 'Female',
  measurements: [
    {
      name: 'My measurements',
      relationship: 'Self',
      gender: 'Female',
      values: {
        neckCm: 35, shoulderCm: 40, chestCm: 94, waistCm: 78, hipsCm: 102, sleeveCm: 58, bicepCm: 30, wristCm: 16,
        backLengthCm: 41, topLengthCm: 66, inseamCm: 76, outseamCm: 101, thighCm: 58, kneeCm: 38, ankleCm: 23, heightCm: 166,
      },
    },
    {
      name: 'Test child',
      relationship: 'Child',
      gender: 'Male',
      values: { chestCm: 62, waistCm: 56, hipsCm: 65, shoulderCm: 28, sleeveCm: 42, inseamCm: 52, heightCm: 118 },
    },
  ],
};
